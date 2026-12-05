using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Macaron.InterfaceDelegation;
using Macaron.MemberExposure;

namespace Macaron.Delegation.Tests;

[TestFixture]
public class DelegationIncrementalGeneratorTests
{
    private static readonly ImmutableArray<MetadataReference> References = Helper.CreateReferences(
        typeof(ImplementAttribute),
        typeof(ExposeAttribute)
    );

    [Test]
    public void ChangingAccessorAccessibility_UpdatesExposeOutputAndPreservesUnrelatedCache()
    {
        const string target = """
            public class Target
            {
                public int Value { get; private set; }
            }
            """;
        const string wrapper =
            """
            using Macaron.MemberExposure;

            public partial class Wrapper
            {
                [Expose(filter: new[] { "Value" })]
                private readonly Target _target = new();
            }
            """;
        const string other =
            """
            using Macaron.MemberExposure;

            public class OtherTarget
            {
                public int Answer => 42;
            }

            public partial class OtherWrapper
            {
                [Expose]
                private readonly OtherTarget _target = new();
            }
            """;
        var compilation = CreateCompilation(("Target.cs", target), ("Wrapper.cs", wrapper), ("Other.cs", other));
        var driver = CreateTrackedDriver();
        var original = Run(ref driver, compilation, out var originalCompilation);
        var originalSource = GetSources(original)
            .Select(static source => source.SourceText.ToString())
            .Single(static source => source.Contains("partial class Wrapper", StringComparison.Ordinal));

        AssertNoCompilationErrors(originalCompilation);
        Assert.That(originalSource, Does.Not.Contain("set => _target.Value"));

        var tree = compilation.SyntaxTrees.Single(static tree => tree.FilePath == "Target.cs");
        var result = Run(
            ref driver,
            compilation.ReplaceSyntaxTree(
                tree,
                tree.WithChangedText(SourceText.From(target.Replace("private set", "set")))
            ),
            out var outputCompilation
        );
        var generatedSource = GetSources(result)
            .Select(static source => source.SourceText.ToString())
            .Single(static source => source.Contains("partial class Wrapper", StringComparison.Ordinal));
        var sourceReasons = GetReasons(result, "ExposeSourceOutput");

        AssertNoCompilationErrors(outputCompilation);
        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty);
            Assert.That(generatedSource, Does.Contain("set => _target.Value = value;"));
            Assert.That(
                sourceReasons,
                Is.EquivalentTo(new[]
                {
                    IncrementalStepRunReason.Modified,
                    IncrementalStepRunReason.Cached,
                })
            );
        });
    }

    [Test]
    public void RecognizesAliasedMemberExposureAttribute()
    {
        const string source =
            """
            using ExposeAlias = Macaron.MemberExposure.ExposeAttribute;

            public sealed class Target { public int Value => 42; }

            public partial class Wrapper
            {
                [ExposeAlias(filter: new[] { "Value" })] private Target _target = new();
            }
            """;
        var compilation = CreateCompilation(("Wrapper.cs", source));
        var driver = CreateTrackedDriver();
        var result = Run(ref driver, compilation, out var outputCompilation);

        AssertNoCompilationErrors(outputCompilation);
        Assert.That(result.Diagnostics, Is.Empty);
        Assert.That(GetSources(result), Has.Length.EqualTo(1));
        Assert.That(GetReasons(result, "ExposeAnalysisOutput"), Is.EqualTo(new[] { IncrementalStepRunReason.New }));
        Assert.That(GetReasons(result, "ImplementAnalysisOutput"), Is.Empty);
    }

    [TestCase("_implement", "ImplementSourceOutput", "ExposeSourceOutput")]
    [TestCase("_expose", "ExposeSourceOutput", "ImplementSourceOutput")]
    public void EditingOneFeature_PreservesOtherGeneratorOutputCache(
        string fieldName,
        string changedTrackingName,
        string cachedTrackingName
    )
    {
        const string source =
            """
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            public interface IRunner { void Run(); }

            public sealed class Target : IRunner
            {
                public void Run() { }
                public int Value => 42;
            }

            public partial class Wrapper : IRunner
            {
                [Implement(typeof(IRunner))] private Target _implement = new();
                [Expose(filter: new[] { "Value" })] private Target _expose = new();
            }
            """;
        var compilation = CreateCompilation(("Wrapper.cs", source));
        var driver = CreateTrackedDriver();
        var original = Run(ref driver, compilation, out var originalCompilation);

        AssertNoCompilationErrors(originalCompilation);

        var oldTree = compilation.SyntaxTrees.Single();
        var newTree = oldTree.WithChangedText(SourceText.From(source.Replace(fieldName, fieldName + "Changed")));
        var result = Run(ref driver, compilation.ReplaceSyntaxTree(oldTree, newTree), out var outputCompilation);

        AssertNoCompilationErrors(outputCompilation);
        Assert.That(result.Diagnostics, Is.Empty);
        Assert.That(GetReasons(result, changedTrackingName), Is.EqualTo(new[] { IncrementalStepRunReason.Modified }));
        Assert.That(GetReasons(result, cachedTrackingName), Is.EqualTo(new[] { IncrementalStepRunReason.Cached }));

        var originalCached = original.Results.Single(result => result.TrackedSteps.ContainsKey(cachedTrackingName));
        var currentCached = result.Results.Single(result => result.TrackedSteps.ContainsKey(cachedTrackingName));

        Assert.That(
            currentCached.GeneratedSources.Single().HintName,
            Is.EqualTo(originalCached.GeneratedSources.Single().HintName)
        );
        Assert.That(
            currentCached.GeneratedSources.Single().SourceText.ToString(),
            Is.EqualTo(originalCached.GeneratedSources.Single().SourceText.ToString())
        );
    }

    [TestCase("Implement", "ImplementSourceOutput", "ImplementAnalysisOutput")]
    [TestCase("Expose", "ExposeSourceOutput", "ExposeAnalysisOutput")]
    public void EditingOneTarget_PreservesOtherTargetOutputCache(
        string attribute,
        string sourceTrackingName,
        string analysisTrackingName
    )
    {
        const string contract =
            """
            public interface IRunner
            {
                void Run();
            }
            """;
        var sourceA =
            $$"""
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            public partial class A : IRunner
            {
                [{{attribute}}]
                private readonly IRunner _implA = null!;
            }
            """;
        var sourceB =
            $$"""
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            public partial class B : IRunner
            {
                [{{attribute}}]
                private readonly IRunner _implB = null!;
            }
            """;
        var compilation = CreateCompilation(("Contract.cs", contract), ("A.cs", sourceA), ("B.cs", sourceB));
        var driver = CreateTrackedDriver();

        Run(ref driver, compilation, out var originalCompilation);
        AssertNoCompilationErrors(originalCompilation);

        var oldTree = compilation.SyntaxTrees.Single(static tree => tree.FilePath == "A.cs");
        var changedTree = oldTree.WithChangedText(SourceText.From(sourceA.Replace("_implA", "_renamedA")));
        var changedCompilation = compilation.ReplaceSyntaxTree(oldTree, changedTree);

        var result = Run(ref driver, changedCompilation, out var outputCompilation);
        var sourceReasons = GetReasons(result, sourceTrackingName);
        var analysisReasons = GetReasons(result, analysisTrackingName);
        var generatedSources = GetSources(result).Select(static source => source.SourceText.ToString()).ToArray();

        AssertNoCompilationErrors(outputCompilation);
        Assert.Multiple(() =>
        {
            Assert.That(
                sourceReasons,
                Is.EquivalentTo(new[]
                {
                    IncrementalStepRunReason.Modified,
                    IncrementalStepRunReason.Cached,
                })
            );
            Assert.That(
                analysisReasons,
                Is.EquivalentTo(new[]
                {
                    IncrementalStepRunReason.Modified,
                    IncrementalStepRunReason.Unchanged,
                })
            );
            Assert.That(generatedSources, Has.Length.EqualTo(2));
            Assert.That(generatedSources, Has.Exactly(1).Contains("_renamedA"));
            Assert.That(generatedSources, Has.Exactly(1).Contains("_implB"));
        });
    }

    [Test]
    public void IgnoresUnrelatedAttributesBeforeSemanticTransform()
    {
        const string source =
            """
            using System;

            namespace Other
            {
                [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter)]
                public sealed class ImplementAttribute : Attribute { }

                [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter)]
                public sealed class ExposeAttribute : Attribute { }
            }

            namespace Example
            {
                [AttributeUsage(AttributeTargets.All)]
                public sealed class NoiseAttribute : Attribute { }

                public sealed record NoiseRecord([Noise] int Value);

                public sealed class NoiseTarget
                {
                    [Obsolete]
                    private int _field;

                    [Noise]
                    public int Value { get; }

                    [Other.Implement]
                    private int _otherImplement;

                    [Other.Expose]
                    private int _otherExpose;
                }
            }
            """;
        var compilation = CreateCompilation(("Noise.cs", source));
        var driver = CreateTrackedDriver();

        var result = Run(ref driver, compilation, out var outputCompilation);

        AssertNoCompilationErrors(outputCompilation);
        Assert.Multiple(() =>
        {
            Assert.That(GetSources(result), Is.Empty);
            Assert.That(GetReasons(result, "ImplementAnalysisOutput"), Is.Empty);
            Assert.That(GetReasons(result, "ExposeAnalysisOutput"), Is.Empty);
        });
    }

    [Test]
    public void RecognizesAliasedImplementAttribute()
    {
        const string source =
            """
            using ImplementAlias = Macaron.InterfaceDelegation.ImplementAttribute;

            public interface IFoo { void Run(); }

            public sealed class Foo : IFoo { public void Run() { } }

            public partial class Wrapper : IFoo
            {
                [ImplementAlias(typeof(IFoo))]
                private readonly IFoo _impl = new Foo();
            }
            """;
        var compilation = CreateCompilation(("Alias.cs", source));
        var driver = CreateTrackedDriver();

        var result = Run(ref driver, compilation, out var outputCompilation);

        AssertNoCompilationErrors(outputCompilation);
        Assert.That(GetSources(result), Has.Length.EqualTo(1));
    }

    [Test]
    public void PromotesNextPartialTarget_WhenCanonicalImplementIsRemoved()
    {
        const string contracts =
            """
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            namespace Example;

            public interface IFoo { void Run(); }

            public sealed class Foo : IFoo { public void Run() { } }
            """;
        const string partA =
            """
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            namespace Example;

            public partial class Wrapper : IFoo
            {
                [Implement(typeof(IFoo))] private readonly IFoo _a = new Foo();
            }
            """;
        const string partB =
            """
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            namespace Example;

            public partial class Wrapper
            {
                [Implement(typeof(IFoo))] private readonly IFoo _b = new Foo();
            }
            """;
        var compilation = CreateCompilation(
            ("Contracts.cs", contracts),
            ("Wrapper.A.cs", partA),
            ("Wrapper.B.cs", partB)
        );
        var driver = CreateTrackedDriver();

        var firstResult = Run(ref driver, compilation, out _);

        Assert.Multiple(() =>
        {
            Assert.That(GetSources(firstResult), Has.Length.EqualTo(1));
            Assert.That(GetSources(firstResult)[0].SourceText.ToString(), Does.Contain("_a.Run()"));
            Assert.That(firstResult.Diagnostics.Count(static diagnostic => diagnostic.Id == "MAID0004"), Is.EqualTo(1));
        });

        var oldTree = compilation.SyntaxTrees.Single(static tree => tree.FilePath == "Wrapper.A.cs");
        var oldText = oldTree.GetText();
        var attributeStart = oldText.ToString().IndexOf("[Implement(typeof(IFoo))] ", StringComparison.Ordinal);
        var changedText = oldText.WithChanges(new TextChange(
            new TextSpan(attributeStart, "[Implement(typeof(IFoo))] ".Length),
            ""
        ));
        var changedTree = oldTree.WithChangedText(changedText);
        var changedCompilation = compilation.ReplaceSyntaxTree(oldTree, changedTree);

        var secondResult = Run(ref driver, changedCompilation, out var outputCompilation);

        AssertNoCompilationErrors(outputCompilation);
        Assert.Multiple(() =>
        {
            Assert.That(GetSources(secondResult), Has.Length.EqualTo(1));
            Assert.That(GetSources(secondResult)[0].SourceText.ToString(), Does.Contain("_b.Run()"));
            Assert.That(
                secondResult.Diagnostics,
                Has.None.Matches<Diagnostic>(static diagnostic => diagnostic.Id == "MAID0004")
            );
        });
    }

    [Test]
    public void CanonicalImplementFollowsCompilationSyntaxTreeOrder()
    {
        const string contracts =
            """
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            namespace Example;

            public interface IFoo { void Run(); }

            public sealed class Foo : IFoo { public void Run() { } }
            """;
        const string partA =
            """
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            namespace Example;

            public partial class Wrapper : IFoo
            {
                [Implement(typeof(IFoo))] private readonly IFoo _a = new Foo();
            }
            """;
        const string partB =
            """
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            namespace Example;

            public partial class Wrapper
            {
                [Implement(typeof(IFoo))] private readonly IFoo _b = new Foo();
            }
            """;
        var compilation = CreateCompilation(
            ("Contracts.cs", contracts),
            ("Wrapper.A.cs", partA),
            ("Wrapper.B.cs", partB)
        );
        var driver = CreateTrackedDriver();

        var firstResult = Run(ref driver, compilation, out _);

        Assert.That(GetSources(firstResult).Single().SourceText.ToString(), Does.Contain("_a.Run()"));

        var reorderedCompilation = compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(
            compilation.SyntaxTrees.Single(static tree => tree.FilePath == "Contracts.cs"),
            compilation.SyntaxTrees.Single(static tree => tree.FilePath == "Wrapper.B.cs"),
            compilation.SyntaxTrees.Single(static tree => tree.FilePath == "Wrapper.A.cs")
        );
        var secondResult = Run(ref driver, reorderedCompilation, out var outputCompilation);

        AssertNoCompilationErrors(outputCompilation);
        Assert.Multiple(() =>
        {
            Assert.That(GetSources(secondResult), Has.Length.EqualTo(1));
            Assert.That(GetSources(secondResult)[0].SourceText.ToString(), Does.Contain("_b.Run()"));
            Assert.That(
                secondResult.Diagnostics.Count(static diagnostic => diagnostic.Id == "MAID0004"),
                Is.EqualTo(1)
            );
        });
    }

    [Test]
    public void AddingPartialModifier_ReplacesDiagnosticsWithCompilableSources()
    {
        const string source = """
            using Macaron.InterfaceDelegation;
            using Macaron.MemberExposure;

            public interface IRunner { void Run(); }

            public sealed class Runner : IRunner { public void Run() { } }

            public sealed class Worker { public int Value => 42; }

            public class Wrapper
            {
                [Implement(typeof(IRunner), Mode = ImplementationMode.Implicit)] private readonly Runner _runner = new();
                [Expose] private readonly Worker _worker = new();
            }
            """;
        var compilation = CreateCompilation(("Wrapper.cs", source));
        var driver = CreateTrackedDriver();
        var firstResult = Run(ref driver, compilation, out var firstCompilation);

        AssertNoCompilationErrors(firstCompilation);
        Assert.That(
            firstResult.Diagnostics.Select(static diagnostic => diagnostic.Id),
            Is.EquivalentTo(new[] { "MAID0001", "MAME0001" })
        );
        Assert.That(GetSources(firstResult), Is.Empty);

        var originalTree = compilation.SyntaxTrees.Single();
        var updatedTree = originalTree.WithChangedText(
            SourceText.From(source.Replace("public class Wrapper", "public partial class Wrapper"))
        );
        var secondResult = Run(
            ref driver,
            compilation.ReplaceSyntaxTree(originalTree, updatedTree),
            out var secondCompilation
        );

        AssertNoCompilationErrors(secondCompilation);
        Assert.That(secondResult.Diagnostics, Is.Empty);
        Assert.That(GetSources(secondResult), Has.Length.EqualTo(2));
        Assert.That(
            GetReasons(secondResult, "ImplementSourceOutput").ToArray(),
            Is.EqualTo(new[] { IncrementalStepRunReason.Modified })
        );
        Assert.That(
            GetReasons(secondResult, "ExposeSourceOutput").ToArray(),
            Is.EqualTo(new[] { IncrementalStepRunReason.Modified })
        );
    }

    [Test]
    public void ChangingOnePartialTargetToExplicitResolvesImplicitCollisionAndKeepsUnrelatedOutput()
    {
        const string contracts =
            """
            using Macaron.InterfaceDelegation;

            public interface IFoo
            {
                int Read();
            }

            public interface IBar
            {
                int Read();
            }

            public interface IOther
            {
                int Other();
            }

            public partial class Unrelated : IOther
            {
                [Implement]
                private IOther _other = null!;
            }
            """;
        const string firstPart =
            """
            using Macaron.InterfaceDelegation;

            public partial class Wrapper : IFoo, IBar
            {
                [Implement(Mode = ImplementationMode.Implicit)]
                private IFoo _foo = null!;
            }
            """;
        const string secondPart =
            """
            using Macaron.InterfaceDelegation;

            public partial class Wrapper
            {
                [Implement(Mode = ImplementationMode.Implicit)]
                private IBar _bar = null!;
            }
            """;
        var compilation = CreateCompilation(
            ("Contracts.cs", contracts),
            ("Wrapper.First.cs", firstPart),
            ("Wrapper.Second.cs", secondPart)
        );
        var driver = CreateTrackedDriver();
        var initial = Run(ref driver, compilation, out _);
        var originalSource = GetSources(initial).Single();

        Assert.That(initial.Diagnostics.Select(static diagnostic => diagnostic.Id), Is.All.EqualTo("MAID0007"));
        Assert.That(initial.Diagnostics, Has.Length.EqualTo(2));

        var previousTree = compilation.SyntaxTrees.Single(static tree => tree.FilePath == "Wrapper.Second.cs");
        var newSource = secondPart.Replace("ImplementationMode.Implicit", "ImplementationMode.Explicit");
        var nextTree = previousTree.WithChangedText(SourceText.From(newSource));
        var updated = Run(ref driver, compilation.ReplaceSyntaxTree(previousTree, nextTree), out var outputCompilation);

        AssertNoCompilationErrors(outputCompilation);

        var updatedSources = GetSources(updated);
        var unrelatedSource = updatedSources.Single(source => source.HintName == originalSource.HintName);
        var reasons = GetReasons(updated, "ImplementSourceOutput");

        Assert.Multiple(() =>
        {
            Assert.That(updated.Diagnostics, Is.Empty);
            Assert.That(updatedSources, Has.Length.EqualTo(3));
            Assert.That(unrelatedSource.SourceText.ToString(), Is.EqualTo(originalSource.SourceText.ToString()));
            Assert.That(reasons, Is.EquivalentTo(new[]
            {
                IncrementalStepRunReason.Cached,
                IncrementalStepRunReason.Modified,
                IncrementalStepRunReason.Modified,
            }));
        });
    }

    private static CSharpCompilation CreateCompilation(params (string Path, string Source)[] sources)
    {
        var syntaxTrees = sources.Select(static source =>
            CSharpSyntaxTree.ParseText(source.Source, path: source.Path)
        );
        return CSharpCompilation.Create(
            assemblyName: "Macaron.Delegation.IncrementalTests",
            syntaxTrees: syntaxTrees,
            references: References,
            options: new CSharpCompilationOptions(
                outputKind: OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable
            )
        );
    }

    private static GeneratorDriver CreateTrackedDriver()
    {
        return CSharpGeneratorDriver.Create(
            generators:
            [
                new ImplementGenerator().AsSourceGenerator(),
                new ExposeGenerator().AsSourceGenerator()
            ],
            additionalTexts: Array.Empty<AdditionalText>(),
            parseOptions: CSharpParseOptions.Default,
            optionsProvider: null,
            driverOptions: new GeneratorDriverOptions(
                disabledOutputs: IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: true
            )
        );
    }

    private static GeneratorDriverRunResult Run(
        ref GeneratorDriver driver,
        Compilation compilation,
        out Compilation outputCompilation
    )
    {
        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out outputCompilation,
            out _
        );
        return driver.GetRunResult();
    }

    private static ImmutableArray<IncrementalStepRunReason> GetReasons(
        GeneratorDriverRunResult result,
        string trackingName
    )
    {
        return [
            ..result.Results
                .SelectMany(result => result.TrackedSteps.TryGetValue(trackingName, out var steps)
                    ? steps
                    : ImmutableArray<IncrementalGeneratorRunStep>.Empty)
                .SelectMany(static step => step.Outputs)
                .Select(static output => output.Reason)
        ];
    }

    private static ImmutableArray<GeneratedSourceResult> GetSources(GeneratorDriverRunResult result)
    {
        return [.. result.Results.SelectMany(static result => result.GeneratedSources)];
    }

    private static void AssertNoCompilationErrors(Compilation compilation)
    {
        var errors = compilation.GetDiagnostics()
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();
        Assert.That(
            errors,
            Is.Empty,
            string.Join(Environment.NewLine, errors.Select(static diagnostic => diagnostic.ToString()))
        );
    }
}
