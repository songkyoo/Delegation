using Macaron.Delegation;
using Microsoft.CodeAnalysis;

namespace Macaron.InterfaceDelegation;

internal sealed record ImplementMemberPlan(
    ImplementGenerationContext Context,
    DelegationMemberGenerationContext Member,
    DelegationDispatch Dispatch,
    ISymbol CallTarget,
    DelegationDispatch? PropertySetterDispatch = null
);
