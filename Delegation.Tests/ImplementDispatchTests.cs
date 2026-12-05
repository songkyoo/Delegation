using Microsoft.CodeAnalysis;

using static Macaron.Delegation.Tests.Helper;

namespace Macaron.Delegation.Tests;

[TestFixture]
public sealed class ImplementDispatchTests
{
    [TestCase("readonly Source<string?> _source = new();", "where __T : global::ISource<string?>")]
    [TestCase("Source<string?> _source { get; } = new();", "((global::ISource<string?>)_source).Read()")]
    [TestCase("readonly ISource<string?> _source = new Source<string?>();", "=> _source.Read();")]
    public void PreservesNullableTypeArgumentsInInferredInterface(string declaration, string expectedDispatch)
    {
        var result = RunGenerator(
            $$"""
            using Macaron.InterfaceDelegation;

            public interface ISource<T>
            {
                T Read();
            }

            public sealed class Source<T> : ISource<T>
            {
                T ISource<T>.Read() => default!;
            }

            public partial class Wrapper : ISource<string?>
            {
                [Implement]
                private {{declaration}}
            }
            """
        );

        AssertSuccessfulGeneration(result);

        var warnings = result.Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);
        var generated = result.GeneratedSources.Single().SourceText.ToString();

        Assert.Multiple(() =>
        {
            Assert.That(warnings, Is.Empty);
            Assert.That(generated, Does.Contain("string? global::ISource<string?>.Read()"));
            Assert.That(generated, Does.Contain(expectedDispatch));
        });
    }

    [TestCase("readonly Source<T> _source = new();", "T1", "T0")]
    [TestCase("Source<T> _source { get; } = new();", "T1", "T0")]
    [TestCase("readonly ISource<T> _source = new Source<T>();", "T1", "T0")]
    [TestCase("readonly Source<T> _source = new();", "T0", "T1")]
    public void RenamesMethodTypeParameterThatShadowsAnEnclosingTypeParameter(
        string declaration,
        string existingTypeParameter,
        string renamedTypeParameter
    )
    {
        var result = RunGenerator(
            $$"""
            using Macaron.InterfaceDelegation;

            public interface ISource<TOuter>
            {
                (TOuter, T, {{existingTypeParameter}}) Convert<T, {{existingTypeParameter}}>(T value, {{existingTypeParameter}} other);
            }

            public sealed class Source<TOuter> : ISource<TOuter>
            {
                (TOuter, T, {{existingTypeParameter}}) ISource<TOuter>.Convert<T, {{existingTypeParameter}}>(T value, {{existingTypeParameter}} other)
                    => (default!, value, other);
            }

            public partial class Outer<T>
            {
                public partial class Wrapper : ISource<T>
                {
                    [Implement]
                    private {{declaration}}
                }
            }
            """
        );

        AssertSuccessfulGeneration(result);
        Assert.That(result.Diagnostics, Is.Empty);

        var generated = result.GeneratedSources.Single().SourceText.ToString();

        Assert.That(generated, Does.Contain($"Convert<{renamedTypeParameter}, {existingTypeParameter}>"));
    }

    [Test]
    public void RenamesTypeParameterReferencesInImplicitMethodConstraints()
    {
        var result = RunGenerator(
            """
            using System.Collections.Generic;
            using Macaron.InterfaceDelegation;

            public interface ISource<TOuter>
            {
                (TOuter, T, TItems) Convert<T, TItems>(T value, TItems items)
                    where T : class
                    where TItems : IEnumerable<T?>;
            }

            public sealed class Source<TOuter> : ISource<TOuter>
            {
                (TOuter, T, TItems) ISource<TOuter>.Convert<T, TItems>(T value, TItems items)
                    => (default!, value, items);
            }

            public partial class Wrapper<T> : ISource<T>
            {
                [Implement(Mode = ImplementationMode.Implicit)]
                private readonly Source<T> _source = new();
            }
            """
        );

        AssertSuccessfulGeneration(result);
        Assert.That(result.Diagnostics, Is.Empty);
    }

    [Test]
    public void ConstrainedHelpersKeepEnclosingTypeParametersVisible()
    {
        var result = RunGenerator(
            """
            using System;
            using Macaron.InterfaceDelegation;

            public interface ISource<TKey, TValue>
            {
                TKey Read<__T>(__T hint);

                TValue Value { get; set; }

                TValue this[TKey __Get] { get; set; }

                event Action<TValue> Changed;
            }

            public sealed class Source<TKey, TValue> : ISource<TKey, TValue>
            {
                TKey ISource<TKey, TValue>.Read<__T>(__T hint) => default!;

                TValue ISource<TKey, TValue>.Value { get; set; } = default!;

                TValue ISource<TKey, TValue>.this[TKey __Get]
                {
                    get => default!;
                    set { }
                }

                event Action<TValue> ISource<TKey, TValue>.Changed
                {
                    add { }
                    remove { }
                }
            }

            public partial class Wrapper<__T, __TImpl> : ISource<__T, __TImpl>
            {
                [Implement]
                private readonly Source<__T, __TImpl> _source = new();
            }
            """
        );

        AssertSuccessfulGeneration(result);
        Assert.That(result.Diagnostics, Is.Empty);
    }

    [TestCase("int Value { get; }", "public int Value { get; private set; }")]
    [TestCase("int Value { set; }", "public int Value { private get; set; }")]
    public void RequiresAccessibilityOnlyForContractAccessors(string contract, string implementation)
    {
        var result = RunGenerator(
            $$"""
            using Macaron.InterfaceDelegation;

            public interface ITarget
            {
                {{contract}}
            }

            public class Target
            {
                {{implementation}}
            }

            public partial class Wrapper : ITarget
            {
                [Implement(typeof(ITarget))]
                private readonly Target _target = new();
            }
            """
        );

        AssertSuccessfulGeneration(result);
        Assert.That(result.Diagnostics, Has.None.Matches<Diagnostic>(static diagnostic => diagnostic.Id == "MAID0005"));
        Assert.That(result.GeneratedSources, Has.Length.EqualTo(1));
    }

    [Test]
    public void UsesNominalContractFastPath_ForDefaultInterfaceImplementation()
    {
        const string sourceCode =
            """
            using Macaron.InterfaceDelegation;

            namespace Macaron.Delegation.Tests;

            public interface IFoo
            {
                void Run() { }
            }

            public sealed class Foo : IFoo
            {
            }

            public partial class Wrapper : IFoo
            {
                [Implement(typeof(IFoo), Mode = ImplementationMode.Implicit)]
                private readonly Foo _impl = new();
            }
            """;

        var result = RunGenerator(sourceCode);

        AssertSuccessfulGeneration(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty);
            Assert.That(result.GeneratedSources, Has.Length.EqualTo(1));
            Assert.That(result.GeneratedSources[0].SourceText.ToString(), Does.Contain("where __T : global::Macaron.Delegation.Tests.IFoo"));
        });
    }

    [Test]
    public void UsesInterfaceDispatch_WhenBaseTypeImplementsInterfaceExplicitly()
    {
        const string sourceCode =
            """
            namespace Macaron.Delegation.Tests;
            using Macaron.InterfaceDelegation;

            public interface IFoo
            {
                void Run();
            }

            public class FooBase : IFoo
            {
                void IFoo.Run() { }
            }

            public sealed class Foo : FooBase
            {
            }

            public partial class Wrapper : IFoo
            {
                [Implement(typeof(IFoo), Mode = ImplementationMode.Implicit)]
                private readonly Foo _impl = new();
            }
            """;

        var result = RunGenerator(sourceCode);

        AssertSuccessfulGeneration(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty);
            Assert.That(result.GeneratedSources, Has.Length.EqualTo(1));
            Assert.That(result.GeneratedSources[0].SourceText.ToString(), Does.Contain("__Run(in _impl)"));
        });
    }

    [Test]
    public void UsesIndexedContractValidation_ForDuckTypedTarget()
    {
        const string sourceCode =
            """
            namespace Macaron.Delegation.Tests;
            using Macaron.InterfaceDelegation;

            public interface IFoo
            {
                void Run(int value);

                int Value { get; }

                int Map(int value);

                string Map(string value);
            }

            public sealed class DuckFoo
            {
                public void Run(int value) { }

                public int Value => 42;

                public int Map(int value) => value;

                public string Map(string value) => value;
            }

            public partial class Wrapper : IFoo
            {
                [Implement(typeof(IFoo), Mode = ImplementationMode.Implicit)]
                private readonly DuckFoo _impl = new();
            }
            """;

        var result = RunGenerator(sourceCode);

        AssertSuccessfulGeneration(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty);
            Assert.That(result.GeneratedSources, Has.Length.EqualTo(1));
            Assert.That(result.GeneratedSources[0].SourceText.ToString(), Does.Contain("=> _impl.Run(value);"));
        });
    }

    [Test]
    public void IgnoresPrivateDefaultInterfaceHelpers()
    {
        const string sourceCode =
            """
            namespace Macaron.Delegation.Tests;
            using Macaron.InterfaceDelegation;

            public interface IFoo
            {
                void Run();

                private void Helper() { }
            }

            public sealed class Foo : IFoo
            {
                public void Run() { }
            }

            public partial class Wrapper : IFoo
            {
                [Implement(typeof(IFoo), Mode = ImplementationMode.Implicit)]
                private readonly Foo _impl = new();
            }
            """;

        var result = RunGenerator(sourceCode);

        AssertSuccessfulGeneration(result);
        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty);
            Assert.That(result.GeneratedSources, Has.Length.EqualTo(1));
            Assert.That(result.GeneratedSources[0].SourceText.ToString(), Does.Contain("__Run(in _impl)"));
            Assert.That(result.GeneratedSources[0].SourceText.ToString(), Does.Not.Contain("Helper"));
        });
    }
}
