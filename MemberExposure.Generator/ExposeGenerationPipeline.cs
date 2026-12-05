using Macaron.Delegation;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Macaron.MemberExposure;

internal static class ExposeGenerationPipeline
{
    public static ImmutableArray<string> Generate(ExposeGenerationContext context, Compilation compilation)
    {
        var executionContext = DelegationGenerationContext.Create(
            declaredSymbol: context.DeclaredSymbol,
            dispatch: new DirectDelegationDispatch(context.DeclaredSymbol.Name)
        );
        var dispatchRenderer = DelegationDispatchRenderer.Create(
            dispatch: executionContext.Dispatch,
            containingType: context.DeclaredSymbol.ContainingType
        );
        var builder = ImmutableArray.CreateBuilder<string>();

        foreach (var symbol in ExposeGenerationPolicy.GetTargetMembers(context, compilation))
        {
            var memberContext = ExposeGenerationPolicy.CreateMemberGenerationContext(
                context,
                symbol,
                implementationIndex: executionContext.ImplementationIndex,
                compilation
            );

            if (memberContext == null)
            {
                continue;
            }

            ExposeRenderingPolicy.RenderMember(
                context: new DelegationRenderingContext(
                    MemberContext: memberContext.Value,
                    TargetSymbol: context.DeclaredSymbol,
                    DispatchRenderer: dispatchRenderer
                ),
                builder
            );
        }

        return builder.ToImmutable();
    }
}
