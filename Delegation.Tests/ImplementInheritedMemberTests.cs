using System.Runtime.Loader;

using static Macaron.Delegation.Tests.Helper;

namespace Macaron.Delegation.Tests;

[TestFixture]
public sealed class ImplementInheritedMemberTests
{
    private const string Contracts =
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

        public interface ICombined : IFoo, IBar
        {
        }

        public sealed class Target : ICombined
        {
            int IFoo.Read() => 1;

            int IBar.Read() => 2;
        }
        """;

    [TestCase("Implement")]
    [TestCase("Implement(Mode = ImplementationMode.Auto)")]
    [TestCase("Implement(Mode = ImplementationMode.Explicit)")]
    public void DispatchesEachInheritedDeclarationThroughItsOwnInterface(string attribute)
    {
        var result = RunGenerator(Contracts + $$"""

            public partial class Wrapper : ICombined
            {
                [{{attribute}}]
                private readonly ICombined _target = new Target();

                public static int Evaluate()
                {
                    var wrapper = new Wrapper();
                    return ((IFoo)wrapper).Read() * 10 + ((IBar)wrapper).Read();
                }
            }
            """);

        Assert.That(Evaluate(result), Is.EqualTo(12));
    }

    [Test]
    public void PreservesExistingExplicitImplementationOfOneInheritedDeclaration()
    {
        var result = RunGenerator(Contracts + """

            public partial class Wrapper : ICombined
            {
                [Implement]
                private ICombined Target { get; } = new Target();

                int IFoo.Read() => 3;

                public static int Evaluate()
                {
                    var wrapper = new Wrapper();
                    return ((IFoo)wrapper).Read() * 10 + ((IBar)wrapper).Read();
                }
            }
            """);

        Assert.That(Evaluate(result), Is.EqualTo(32));
    }

    [Test]
    public void GeneratesOneExplicitImplementationForAnInheritedDiamond()
    {
        var result = RunGenerator(
            """
            using Macaron.InterfaceDelegation;

            public interface IBase<T>
            {
                T Read();
            }

            public interface ILeft : IBase<int> { }

            public interface IRight : IBase<int> { }

            public partial class Wrapper : ILeft, IRight
            {
                [Implement(typeof(ILeft))]
                [Implement(typeof(IRight))]
                private readonly Target _target = new();
            }

            public sealed class Target : ILeft, IRight
            {
                int IBase<int>.Read() => 1;
            }
            """
        );

        AssertSuccessfulGeneration(result);

        var generated = result.GeneratedSources.Single().SourceText.ToString();

        Assert.That(generated, Does.Contain("int global::IBase<int>.Read()"));
    }

    [Test]
    public void ReportsDifferentReceiversForTheSameInheritedExplicitMember()
    {
        var result = RunGenerator(
            """
            using Macaron.InterfaceDelegation;

            public interface IBase
            {
                int Read();
            }

            public interface ILeft : IBase { }

            public interface IRight : IBase { }

            public partial class Wrapper : ILeft, IRight
            {
                [Implement]
                private ILeft _left = null!;

                [Implement]
                private IRight _right = null!;
            }
            """
        );

        AssertConflict(result, "MAID0008");
    }

    [Test]
    public void ExplicitDispatchesHiddenPropertiesAndEventsThroughTheirDeclaringInterfaces()
    {
        var result = RunGenerator(
            """
            using System;
            using Macaron.InterfaceDelegation;

            public interface IBase
            {
                int Value { get; }

                event Action Changed;
            }

            public interface IDerived : IBase
            {
                new int Value { get; }

                new event Action Changed;
            }

            public sealed class Target : IDerived
            {
                int IBase.Value => 1;

                int IDerived.Value => 2;

                event Action IBase.Changed
                {
                    add => value();
                    remove { }
                }

                event Action IDerived.Changed
                {
                    add { }
                    remove => value();
                }
            }

            public partial class Wrapper : IDerived
            {
                [Implement(Mode = ImplementationMode.Explicit)]
                private readonly Target _target = new();

                public static int Evaluate()
                {
                    IDerived wrapper = new Wrapper();
                    var sum = 0;
                    Action onChanged = () => sum = sum * 10 + 3;
                    ((IBase)wrapper).Changed += onChanged;
                    wrapper.Changed += onChanged;
                    ((IBase)wrapper).Changed -= onChanged;
                    wrapper.Changed -= onChanged;
                    return sum * 100 + ((IBase)wrapper).Value * 10 + wrapper.Value;
                }
            }
            """
        );

        Assert.That(Evaluate(result), Is.EqualTo(3312));
    }

    [Test]
    public void DispatchesAnInheritedGenericMethodWithItsTypeArgument()
    {
        var result = RunGenerator(
            """
            using Macaron.InterfaceDelegation;

            public interface IBase
            {
                int GetSize<T>() where T : System.IFormattable;
            }

            public interface IDerived : IBase { }

            public sealed class Target : IDerived
            {
                public int GetSize<T>() where T : System.IFormattable => typeof(T) == typeof(int) ? 4 : 0;
            }

            public partial class Wrapper : IDerived
            {
                [Implement]
                private IDerived Target { get; } = new Target();

                public static int Evaluate() => ((IBase)new Wrapper()).GetSize<int>();
            }
            """
        );

        Assert.That(Evaluate(result), Is.EqualTo(4));
    }

    [Test]
    public void DistinguishesConstructedBaseInterfacesThatDeclareTheSameMethodSignature()
    {
        var result = RunGenerator(
            """
            using Macaron.InterfaceDelegation;

            public interface IBase<T>
            {
                int Read();
            }

            public interface ICombined : IBase<int>, IBase<string> { }

            public sealed class Target : ICombined
            {
                int IBase<int>.Read() => 1;

                int IBase<string>.Read() => 2;
            }

            public partial class Wrapper : ICombined
            {
                [Implement]
                private ICombined Target { get; } = new Target();

                public static int Evaluate()
                {
                    var wrapper = new Wrapper();
                    return ((IBase<int>)wrapper).Read() * 10 + ((IBase<string>)wrapper).Read();
                }
            }
            """
        );

        Assert.That(Evaluate(result), Is.EqualTo(12));
    }

    [Test]
    public void AutoReportsConflictingOverrideCandidates()
    {
        var result = RunGenerator(Contracts + """

            public abstract class Base
            {
                public abstract int Read();
            }

            public partial class Wrapper : Base, ICombined
            {
                [Implement]
                private readonly ICombined _target = new Target();
            }
            """);

        AssertConflict(result, "MAID0006");
    }

    [Test]
    public void AutoKeepsUserOverrideAndDelegatesBothInheritedInterfaceMembers()
    {
        var result = RunGenerator(Contracts + """

            public abstract class Base
            {
                public abstract int Read();
            }

            public partial class Wrapper : Base, ICombined
            {
                [Implement]
                private ICombined Target { get; } = new Target();

                public override int Read() => 3;

                public static int Evaluate()
                {
                    var wrapper = new Wrapper();
                    return wrapper.Read() * 100 + ((IFoo)wrapper).Read() * 10 + ((IBar)wrapper).Read();
                }
            }
            """);

        Assert.That(Evaluate(result), Is.EqualTo(312));
    }

    [Test]
    public void ImplicitReportsConflictingInterfaceDispatchOnTheSameReceiver()
    {
        var result = RunGenerator(Contracts + """

            public partial class Wrapper : ICombined
            {
                [Implement(Mode = ImplementationMode.Implicit)]
                private readonly ICombined _target = new Target();
            }
            """);

        AssertConflict(result, "MAID0007");
    }

    [Test]
    public void ImplicitReportsConflictingReceiversAcrossAttributes()
    {
        var result = RunGenerator(Contracts + """

            public partial class Wrapper : ICombined
            {
                [Implement(Mode = ImplementationMode.Implicit)]
                private readonly IFoo _foo = new Target();

                [Implement(Mode = ImplementationMode.Implicit)]
                private readonly IBar _bar = new Target();
            }
            """);

        AssertConflict(result, "MAID0007");
    }

    [Test]
    public void ImplicitSharesOnePublicMethodWhenBothContractsCallTheSameDuckTypedMethod()
    {
        var result = RunGenerator(Contracts + """

            public sealed class Duck
            {
                public int Read() => 4;
            }

            public partial class Wrapper : ICombined
            {
                [Implement(typeof(ICombined), Mode = ImplementationMode.Implicit)]
                private readonly Duck _target = new();

                public static int Evaluate()
                {
                    var wrapper = new Wrapper();
                    return ((IFoo)wrapper).Read() * 10 + ((IBar)wrapper).Read();
                }
            }
            """);

        Assert.That(Evaluate(result), Is.EqualTo(44));
    }

    [Test]
    public void AutoSharesOneOverrideWhenBothInterfacesMapToTheSameMethodOnASealedReceiver()
    {
        var result = RunGenerator(Contracts + """

            public sealed class SharedTarget : ICombined
            {
                public int Read() => 4;
            }

            public abstract class Base
            {
                public abstract int Read();
            }

            public partial class Wrapper : Base, ICombined
            {
                [Implement]
                private readonly SharedTarget _target = new();

                public static int Evaluate()
                {
                    var wrapper = new Wrapper();
                    return wrapper.Read() * 100 + ((IFoo)wrapper).Read() * 10 + ((IBar)wrapper).Read();
                }
            }
            """);
        var generated = result.GeneratedSources.Single().SourceText.ToString();

        Assert.That(generated, Does.Contain("public override int Read()"));
        Assert.That(Evaluate(result), Is.EqualTo(444));
    }

    [Test]
    public void AutoMatchesTypeParametersByPositionWhenSharingAGenericOverride()
    {
        var result = RunGenerator(
            """
            using Macaron.InterfaceDelegation;

            public interface IFoo
            {
                T Echo<T>(T value);
            }

            public interface IBar
            {
                TItem Echo<TItem>(TItem value);
            }

            public interface ICombined : IFoo, IBar { }

            public sealed class Duck
            {
                public TValue Echo<TValue>(TValue value) => value;
            }

            public abstract class Base
            {
                public abstract TValue Echo<TValue>(TValue value);
            }

            public partial class Wrapper : Base, ICombined
            {
                [Implement(typeof(ICombined))]
                private readonly Duck _target = new();

                public static int Evaluate() => new Wrapper().Echo(4);
            }
            """
        );

        Assert.That(Evaluate(result), Is.EqualTo(4));
    }

    [Test]
    public void ImplicitSharesTheSameConcreteMethodForNominalAndStructuralDelegation()
    {
        var result = RunGenerator(Contracts + """

            public sealed class PartialTarget : IFoo
            {
                public int Read() => 4;
            }

            public partial class Wrapper : ICombined
            {
                [Implement(typeof(ICombined), Mode = ImplementationMode.Implicit)]
                private readonly PartialTarget _target = new();

                public static int Evaluate()
                {
                    var wrapper = new Wrapper();
                    return ((IFoo)wrapper).Read() * 10 + ((IBar)wrapper).Read();
                }
            }
            """);

        Assert.That(Evaluate(result), Is.EqualTo(44));
    }

    [Test]
    public void ImplicitSharesBothPropertyAccessorsWhenTheContractsMapToTheSameProperty()
    {
        var result = RunGenerator(
            """
            using Macaron.InterfaceDelegation;

            public interface IRead
            {
                int Value { get; }
            }

            public interface IWrite
            {
                int Value { set; }
            }

            public interface ICombined : IRead, IWrite { }

            public sealed class Target : ICombined
            {
                public int Value { get; set; }
            }

            public partial class Wrapper : ICombined
            {
                [Implement(Mode = ImplementationMode.Implicit)]
                private readonly Target _target = new();

                public static int Evaluate()
                {
                    var wrapper = new Wrapper();
                    ((IWrite)wrapper).Value = 4;
                    return ((IRead)wrapper).Value;
                }
            }
            """
        );

        Assert.That(Evaluate(result), Is.EqualTo(4));
    }

    [Test]
    public void ImplicitReportsIncompatibleReturnTypesOnCollidingPublicDeclarations()
    {
        var result = RunGenerator(
            """
            using Macaron.InterfaceDelegation;

            public interface IFoo
            {
                int Read<T>(T value);
            }

            public interface IBar
            {
                string Read<TItem>(TItem value);
            }

            public interface ICombined : IFoo, IBar { }

            public partial class Wrapper : ICombined
            {
                [Implement(Mode = ImplementationMode.Implicit)]
                private ICombined _target = null!;
            }
            """
        );

        AssertConflict(result, "MAID0007");
    }

    private static void AssertConflict(GeneratorTestResult result, string diagnosticId)
    {
        var diagnostics = result.Diagnostics.Select(static diagnostic => diagnostic.Id).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(diagnostics, Does.Contain(diagnosticId));
            Assert.That(diagnostics, Does.Not.Contain("CS0111"));
            Assert.That(result.GeneratedSources, Is.Empty);
        });
    }

    private static int Evaluate(GeneratorTestResult result)
    {
        AssertSuccessfulGeneration(result);
        Assert.That(result.Diagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MAID")), Is.Empty);

        using var stream = new MemoryStream();
        var emit = result.OutputCompilation.Emit(stream);

        Assert.That(emit.Success, Is.True);

        stream.Position = 0;

        var context = new AssemblyLoadContext(name: null, isCollectible: true);

        try
        {
            var assembly = context.LoadFromStream(stream);
            var evaluate = assembly.GetType("Wrapper")!.GetMethod("Evaluate")!;

            return (int)evaluate.Invoke(null, null)!;
        }
        finally
        {
            context.Unload();
        }
    }
}
