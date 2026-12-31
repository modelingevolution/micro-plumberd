using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using MicroPlumberd.Services.Identity.Aggregates;

namespace MicroPlumberd.Services.Identity.ReadModels
{
    /// <summary>
    /// Consolidated read model for users with multiple lookup dictionaries.
    /// Exposes <see cref="Items"/>, a read-only observable collection, for UI binding.
    /// </summary>
    [EventHandler]
    [OutputStream("UsersModel_v1")]
    public partial class UsersModel : ICaughtUpHandler
    {

        // Readiness (feature-001 design.md §2): the seed runner waits for this before its first read.
        private readonly TaskCompletionSource _live = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Completes once the subscription feeding this read model has replayed history and gone live
        /// (<see cref="ICaughtUpHandler.CaughtUp"/>). Completes once and stays completed.
        /// </summary>
        public Task Live => _live.Task;

        /// <summary>
        /// Called by the subscription runner on the history-to-live boundary; completes <see cref="Live"/>.
        /// </summary>
        public Task CaughtUp()
        {
            _live.TrySetResult();
            return Task.CompletedTask;
        }
        // Primary collection - clustered index
        private readonly ConcurrentDictionary<UserIdentifier, User> _usersById = new();

        // Accounts whose password is read and whose profile is not yet: the stream may hold them in either order.
        private readonly ConcurrentDictionary<UserIdentifier, User> _withoutProfile = new();

        // Observable collection for UI binding
        private readonly ObservableCollection<User> _items = new();
        private readonly ReadOnlyObservableCollection<User> _readOnlyItems;

        // Lookup dictionaries - direct references to the same User objects
        private readonly ConcurrentDictionary<string, User> _usersByNormalizedName = new();
        private readonly ConcurrentDictionary<string, User> _usersByNormalizedEmail = new();
        private readonly ConcurrentDictionary<ExternalLoginLookupKey, User> _usersByExternalLogin = new();

        /// <summary>Creates the empty model; the subscription fills it.</summary>
        public UsersModel() => _readOnlyItems = new(_items);

        /// <summary>
        /// The users for UI binding: a user added or deleted raises CollectionChanged.
        /// </summary>
        public ReadOnlyObservableCollection<User> Items => _readOnlyItems;

        /// <summary>
        /// Gets all users in the read model.
        /// </summary>
        /// <returns>An immutable list of all users.</returns>
        public ImmutableList<User> GetAllUsers() => _usersById.Values.ToImmutableList();

        #region Event Handlers

        private async Task Given(Metadata m, UserProfileCreated ev)
        {
            var userId = m.StreamId<UserIdentifier>();
            if (!_withoutProfile.TryRemove(userId, out var user))
                user = new User { Id = userId.ToString() };
            user.UserName = ev.UserName;
            user.NormalizedUserName = ev.NormalizedUserName;
            user.Email = ev.Email;
            user.NormalizedEmail = ev.NormalizedEmail;
            user.PhoneNumber = ev.PhoneNumber;

            // Add to primary collection
            if (_usersById.TryAdd(userId, user))
            {
                // Add to observable collection for UI
                _items.Add(user);

                // Add to lookups - same reference
                if (!string.IsNullOrEmpty(ev.NormalizedUserName))
                {
                    _usersByNormalizedName.TryAdd(ev.NormalizedUserName, user);
                }

                if (!string.IsNullOrEmpty(ev.NormalizedEmail))
                {
                    _usersByNormalizedEmail.TryAdd(ev.NormalizedEmail, user);
                }
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, IdentityUserCreated ev)
        {
            var user = UserOf(m.StreamId<UserIdentifier>());
            // A password that is there already is a changed one, stored before the account's first.
            user.PasswordHash ??= ev.PasswordHash;
            user.LockoutEnabled = ev.LockoutEnabled;

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, UserNameChanged ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                // Remove from old lookup
                if (!string.IsNullOrEmpty(user.NormalizedUserName))
                {
                    _usersByNormalizedName.TryRemove(user.NormalizedUserName, out _);
                }

                // Update the user
                user.UserName = ev.UserName;
                user.NormalizedUserName = ev.NormalizedUserName;

                // Add to lookup with updated normalized name
                if (!string.IsNullOrEmpty(ev.NormalizedUserName))
                {
                    _usersByNormalizedName.TryAdd(ev.NormalizedUserName, user);
                }
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, EmailChanged ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                // Remove from old lookup
                if (!string.IsNullOrEmpty(user.NormalizedEmail))
                {
                    _usersByNormalizedEmail.TryRemove(user.NormalizedEmail, out _);
                }

                // Update the user
                user.Email = ev.Email;
                user.NormalizedEmail = ev.NormalizedEmail;
                user.EmailConfirmed = false; // Reset confirmation on email change

                // Add to lookup with updated normalized email
                if (!string.IsNullOrEmpty(ev.NormalizedEmail))
                {
                    _usersByNormalizedEmail.TryAdd(ev.NormalizedEmail, user);
                }
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, EmailConfirmed ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                user.EmailConfirmed = true;
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, PhoneNumberChanged ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                user.PhoneNumber = ev.PhoneNumber;
                user.PhoneNumberConfirmed = false; // Reset confirmation on phone change
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, PhoneNumberConfirmed ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                user.PhoneNumberConfirmed = true;
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, PasswordChanged ev)
        {
            UserOf(m.StreamId<UserIdentifier>()).PasswordHash = ev.PasswordHash;

            await Task.CompletedTask;
        }

      
        private async Task Given(Metadata m, TwoFactorChanged ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                user.TwoFactorEnabled = ev.TwoFactorEnabled;
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, LockoutEnabledChanged ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                user.LockoutEnabled = ev.LockoutEnabled;
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, LockoutEndChanged ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                user.LockoutEnd = ev.LockoutEnd;
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, AccessFailedCountChanged ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                user.AccessFailedCount = ev.AccessFailedCount;
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, ExternalLoginAdded ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            if (_usersById.TryGetValue(userId, out var user))
            {
                // Create a composite key for the external login (provider is normalized to uppercase)
                var loginKey = ExternalLoginLookupKey.From(ev.Provider, ev.ProviderKey);

                // Add to lookup - same reference to the user
                _usersByExternalLogin.TryAdd(loginKey, user);
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, ExternalLoginRemoved ev)
        {
            // Create a composite key for the external login (provider is normalized to uppercase)
            var loginKey = ExternalLoginLookupKey.From(ev.Provider, ev.ProviderKey);

            // Remove from lookup
            _usersByExternalLogin.TryRemove(loginKey, out _);

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, UserProfileDeleted ev)
        {
            var userId = m.StreamId<UserIdentifier>();

            // Remove from primary collection
            if (_usersById.TryRemove(userId, out var user))
            {
                // Remove from observable collection for UI
                _items.Remove(user);

                // Remove from lookups
                if (!string.IsNullOrEmpty(user.NormalizedUserName))
                {
                    _usersByNormalizedName.TryRemove(user.NormalizedUserName, out _);
                }

                if (!string.IsNullOrEmpty(user.NormalizedEmail))
                {
                    _usersByNormalizedEmail.TryRemove(user.NormalizedEmail, out _);
                }

                // Remove all external login entries - need to scan
                foreach (var loginKey in _usersByExternalLogin.Where(kvp => ReferenceEquals(kvp.Value, user))
                    .Select(kvp => kvp.Key).ToList())
                {
                    _usersByExternalLogin.TryRemove(loginKey, out _);
                }
            }

            await Task.CompletedTask;
        }

        private async Task Given(Metadata m, IdentityUserDeleted ev)
        {
            // User is already handled in UserProfileDeleted
            await Task.CompletedTask;
        }

        #endregion

        #region Query Methods

        /// <summary>
        /// Gets a user by ID
        /// </summary>
        public User GetById(UserIdentifier id)
        {
            _usersById.TryGetValue(id, out var user);
            return user;
        }

        /// <summary>
        /// Gets a user by normalized username
        /// </summary>
        public User GetByNormalizedUserName(string normalizedUserName)
        {
            if (string.IsNullOrEmpty(normalizedUserName))
                return null;

            _usersByNormalizedName.TryGetValue(normalizedUserName, out var user);
            return user;
        }

        /// <summary>
        /// Gets a user by normalized email
        /// </summary>
        public User GetByNormalizedEmail(string normalizedEmail)
        {
            if (string.IsNullOrEmpty(normalizedEmail))
                return null;

            _usersByNormalizedEmail.TryGetValue(normalizedEmail, out var user);
            return user;
        }

        /// <summary>
        /// Gets a user by external login provider and key.
        /// The provider name is normalized to uppercase for lookup.
        /// </summary>
        public User GetByExternalLogin(string loginProvider, string providerKey)
        {
            if (string.IsNullOrEmpty(loginProvider) || string.IsNullOrEmpty(providerKey))
                return null;

            var loginKey = new ExternalLoginLookupKey(loginProvider, providerKey);

            _usersByExternalLogin.TryGetValue(loginKey, out var user);
            return user;
        }

        /// <summary>
        /// Gets a user ID by normalized username
        /// </summary>
        public UserIdentifier GetIdByNormalizedUserName(string normalizedUserName)
        {
            var user = GetByNormalizedUserName(normalizedUserName);
            return user != null ? GetUserIdentifier(user.Id) : default;
        }

        /// <summary>
        /// Gets a user ID by normalized email
        /// </summary>
        public UserIdentifier GetIdByNormalizedEmail(string normalizedEmail)
        {
            var user = GetByNormalizedEmail(normalizedEmail);
            return user != null ? GetUserIdentifier(user.Id) : default;
        }

        /// <summary>
        /// Gets a user ID by external login provider and key
        /// </summary>
        public UserIdentifier GetIdByExternalLogin(string loginProvider, string providerKey)
        {
            var user = GetByExternalLogin(loginProvider, providerKey);
            return user != null ? GetUserIdentifier(user.Id) : default;
        }

        #endregion

        #region Helper Methods

        /// <summary>The user with this id, or the one that waits for its profile.</summary>
        private User UserOf(UserIdentifier id) =>
            _usersById.TryGetValue(id, out var user) ? user : _withoutProfile.GetOrAdd(id, i => new User { Id = i.ToString() });

        private UserIdentifier GetUserIdentifier(string userId)
        {
            return UserIdentifier.Parse(userId, null);
        }

        #endregion
    }
}