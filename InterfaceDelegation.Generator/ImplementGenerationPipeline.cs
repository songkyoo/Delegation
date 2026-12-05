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
            var dispatchRenderer = DelegationDispatchRenderer.Create(member.Dispatch);
            var propertySetterRenderer = member.PropertySetterDispatch == null
                ? null
                : DelegationDispatchRenderer.Create(member.PropertySetterDispatch);

            ImplementRenderingPolicy.RenderMember(
                context: new DelegationRenderingContext(
                    MemberContext: member.Member,
                    DispatchRenderer: dispatchRenderer,
                    PropertySetterRenderer: propertySetterRenderer
                ),
                builder
            );
        }

        return builder.ToImmutable();
    }
}
