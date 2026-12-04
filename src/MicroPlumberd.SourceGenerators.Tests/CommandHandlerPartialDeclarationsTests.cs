using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Xunit;
using Xunit.Abstractions;

namespace MicroPlumberd.SourceGenerators.Tests;

/// <summary>
/// A [CommandHandler] class may be split over several partial declarations in several files. Every public
/// Handle(id, cmd) of every declaration must be in the generated dispatch and CommandTypes, whichever declaration
/// carries the attribute (observed in a consumer on 1.3.11.1 and 1.4.0: Handle methods of the other files were left out,
/// so their commands were not registered in-process and went to the store bus).
/// </summary>
public class CommandHandlerPartialDeclarationsTests
{
    private readonly ITestOutputHelper _output;

    public CommandHandlerPartialDeclarationsTests(ITestOutputHelper output) => _output = output;

    private const string Commands = @"
namespace TestNamespace
{
    public record CreateFoo(string Name);
    public record RenameFoo(string Name);
}";

    private const string FirstWithAttribute = @"
using System.Threading.Tasks;
using MicroPlumberd.Services;

namespace TestNamespace
{
    [CommandHandler]
    public partial class FooCommandHandler
    {
        public Task Handle(string id, CreateFoo cmd) => Task.CompletedTask;
    }
}";

    private const string FirstWithoutAttribute = @"
using System.Threading.Tasks;
using MicroPlumberd.Services;

namespace TestNamespace
{
    public partial class FooCommandHandler
    {
        public Task Handle(string id, CreateFoo cmd) => Task.CompletedTask;
    }
}";

    private const string SecondWithoutAttribute = @"
using System.Threading.Tasks;

namespace TestNamespace
{
    public partial class FooCommandHandler
    {
        public Task<string> Handle(string id, RenameFoo cmd) => Task.FromResult(cmd.Name);
    }
}";

    private const string SecondWithAttribute = @"
using System.Threading.Tasks;
using MicroPlumberd.Services;

namespace TestNamespace
{
    [CommandHandler]
    public partial class FooCommandHandler
    {
        public Task<string> Handle(string id, RenameFoo cmd) => Task.FromResult(cmd.Name);
    }
}";

    [Fact]
    public void Generate_AttributeOnFirstDeclaration_IncludesHandleMethodsOfBothDeclarations()
    {
        var generated = RunGenerator(out var errors, Commands, FirstWithAttribute, SecondWithoutAttribute);

        AssertBothCommands(generated);
        Assert.Empty(errors);
    }

    [Fact]
    public void Generate_AttributeOnSecondDeclaration_IncludesHandleMethodsOfBothDeclarations()
    {
        var generated = RunGenerator(out var errors, Commands, FirstWithoutAttribute, SecondWithAttribute);

        AssertBothCommands(generated);
        Assert.Empty(errors);
    }

    [Fact]
    public void Generate_SingleDeclaration_OutputUnchanged()
    {
        const string single = @"
using System.Threading.Tasks;
using MicroPlumberd.Services;

namespace TestNamespace
{
    [CommandHandler]
    public partial class FooCommandHandler
    {
        public Task Handle(string id, CreateFoo cmd) => Task.CompletedTask;
        public Task<string> Handle(string id, RenameFoo cmd) => Task.FromResult(cmd.Name);
    }
}";
        var generated = RunGenerator(out var errors, Commands, single);

        Assert.Empty(errors);
        // Captured from the generator before the partial-declarations fix (1.4.0).
        Assert.Equal(ExpectedSingleDeclarationOutput.ReplaceLineEndings(), generated.ReplaceLineEndings());
    }

    private const string ExpectedSingleDeclarationOutput = @"#nullable enable annotations

using System.Threading.Tasks;
using MicroPlumberd.Services;
using Microsoft.Extensions.DependencyInjection;

namespace TestNamespace;

partial class FooCommandHandler : IServiceTypeRegister, ICommandHandler<string,CreateFoo>, ICommandHandler<string,RenameFoo>
{
    async Task<object?> ICommandHandler<string,CreateFoo>.Execute(string id, CreateFoo cmd) { await this.Handle(id, cmd); return null; }
    async Task<object?> ICommandHandler<string,RenameFoo>.Execute(string id, RenameFoo cmd) => await this.Handle(id, cmd);

    /// <inheritdoc/>
    public async Task<object?> Execute(string id, object command) => command switch
    {
        CreateFoo c => await ((ICommandHandler<CreateFoo>)this).Execute(id, c),
        RenameFoo c => await ((ICommandHandler<RenameFoo>)this).Execute(id, c),
        _ => null
    };

    static IServiceCollection IServiceTypeRegister.RegisterHandlers(IServiceCollection services, bool scoped)
    {
        if(scoped)
        {
            services.AddScoped<ICommandHandler<CreateFoo>, FooCommandHandler>();
            services.Decorate<ICommandHandler<CreateFoo>, CommandHandlerAttributeValidator<CreateFoo>>();
            services.AddScoped<ICommandHandler<RenameFoo>, FooCommandHandler>();
            services.Decorate<ICommandHandler<RenameFoo>, CommandHandlerAttributeValidator<RenameFoo>>();
        }
        else
        {
            services.AddSingleton<FooCommandHandler>();
            services.AddSingleton<ICommandHandler<CreateFoo>>(sp => sp.GetRequiredService<FooCommandHandler>());
            services.Decorate<ICommandHandler<CreateFoo>, CommandHandlerAttributeValidator<CreateFoo>>();
            services.AddSingleton<ICommandHandler<RenameFoo>>(sp => sp.GetRequiredService<FooCommandHandler>());
            services.Decorate<ICommandHandler<RenameFoo>, CommandHandlerAttributeValidator<RenameFoo>>();
        }
        return services;
    }

    private static readonly System.Type[] _commandTypes = new[] { typeof(CreateFoo), typeof(RenameFoo) };
    private static readonly System.Type[] _returnTypes = new[] { typeof(string) };
    private static readonly System.Type[] _faultTypes = System.Array.Empty<System.Type>();

    static IEnumerable<System.Type> IServiceTypeRegister.CommandTypes => _commandTypes;
    static IEnumerable<System.Type> IServiceTypeRegister.ReturnTypes => _returnTypes;
    static IEnumerable<System.Type> IServiceTypeRegister.FaultTypes => _faultTypes;
}
";

    private static void AssertBothCommands(string generated)
    {
        Assert.Contains("ICommandHandler<string,CreateFoo>", generated);
        Assert.Contains("ICommandHandler<string,RenameFoo>", generated);
        Assert.Contains("CreateFoo c => await ((ICommandHandler<CreateFoo>)this).Execute(id, c),", generated);
        Assert.Contains("RenameFoo c => await ((ICommandHandler<RenameFoo>)this).Execute(id, c),", generated);
        Assert.Contains("new[] { typeof(CreateFoo), typeof(RenameFoo) }", generated);
        Assert.Contains("new[] { typeof(string) }", generated); // _returnTypes from the second declaration's Task<string>
    }

    /// <summary>Runs the generator over one syntax tree per source and returns the single generated file; the errors are
    /// those of the whole resulting compilation (user code plus generated code) against the real MicroPlumberd assemblies.</summary>
    private string RunGenerator(out ImmutableArray<Diagnostic> errors, params string[] sources)
    {
        var parse = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var trees = new[] { CSharpSyntaxTree.ParseText(ImplicitUsings, parse, path: "GlobalUsings.g.cs") }
            .Concat(sources.Select((s, i) => CSharpSyntaxTree.ParseText(s, parse, path: $"File{i}.cs")))
            .ToArray();
        var compilation = CSharpCompilation.Create("Consumer", trees, References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new[] { new CommandHandlerSourceGenerator().AsSourceGenerator() }, parseOptions: parse);
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

        var generated = output.SyntaxTrees.Except(compilation.SyntaxTrees).ToArray();
        foreach (var tree in generated) _output.WriteLine($"// {tree.FilePath}\n{tree}");
        errors = generatorDiagnostics.Concat(output.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();
        foreach (var d in errors) _output.WriteLine(d.ToString());

        Assert.Single(generated);
        return generated[0].ToString();
    }

    private const string ImplicitUsings = @"
global using global::System;
global using global::System.Collections.Generic;
global using global::System.Linq;
global using global::System.Threading.Tasks;
";

    private static readonly Lazy<MetadataReference[]> References = new(() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(p => p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToArray());
}
