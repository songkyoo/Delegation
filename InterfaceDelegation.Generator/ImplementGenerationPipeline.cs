using Macaron.Delegation;
using System.Collections.Immutable;

namespace Macaron.InterfaceDelegation;

internal static class ImplementGenerationPipeline
{
    public static ImmutableArray<string> Generate(IEnumerable<ImplementMemberPlan> members)
    {
        var builder = ImmutableArray.CreateBuilder<string>();
        foreach (var member in members)
        {
            var targetSymbol = member.Context.DeclaredSymbol;
            var containingType = targetSymbol.ContainingType;
            var generatedMember = member.Member.Symbol;

            var dispatchRenderer = DelegationDispatchRenderer.Create(
                dispatch: member.Dispatch,
                containingType,
                generatedMember
            );
            var propertySetterRenderer = member.PropertySetterDispatch == null
                ? null
                : DelegationDispatchRenderer.Create(
                    dispatch: member.PropertySetterDispatch,
                    containingType,
                    generatedMember
                );

            ImplementRenderingPolicy.RenderMember(
                context: new DelegationRenderingContext(
                    MemberContext: member.Member,
                    TargetSymbol: targetSymbol,
                    DispatchRenderer: dispatchRenderer,
                    PropertySetterRenderer: propertySetterRenderer
                ),
                builder
            );
        }

        return builder.ToImmutable();
    }
}
