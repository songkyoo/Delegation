using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Macaron.Delegation;

internal sealed class MemberImplementationIndex
{
    private readonly record struct MethodLookupKey(
        string Name,
        int Arity,
        int ParameterCount,
        int ParameterHash
    );

    private readonly record struct PropertyLookupKey(
        string Name,
        int ParameterCount,
        int SignatureHash
    );

    private readonly record struct EventLookupKey(
        string Name,
        int TypeHash
    );

    private sealed record MemberLookups(
        ImmutableDictionary<MethodLookupKey, ImmutableArray<IMethodSymbol>> Methods,
        ImmutableDictionary<PropertyLookupKey, ImmutableArray<IPropertySymbol>> Properties,
        ImmutableDictionary<EventLookupKey, ImmutableArray<IEventSymbol>> Events
    );

    private readonly MemberLookups _implicitMembers;
    private readonly HashSet<ISymbol> _explicitMembers;

    public static MemberImplementationIndex Create(IEnumerable<ISymbol> memberSymbols)
    {
        var implicitMethods = new List<IMethodSymbol>();
        var implicitProperties = new List<IPropertySymbol>();
        var implicitEvents = new List<IEventSymbol>();
        var explicitMembers = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        foreach (var memberSymbol in memberSymbols)
        {
            switch (memberSymbol)
            {
                case IMethodSymbol { MethodKind: MethodKind.ExplicitInterfaceImplementation } methodSymbol:
                {
                    explicitMembers.UnionWith(methodSymbol.ExplicitInterfaceImplementations);

                    break;
                }
                case IMethodSymbol { MethodKind: MethodKind.Ordinary } methodSymbol:
                {
                    implicitMethods.Add(methodSymbol);

                    break;
                }
                case IPropertySymbol { ExplicitInterfaceImplementations.IsEmpty: false } propertySymbol:
                {
                    explicitMembers.UnionWith(propertySymbol.ExplicitInterfaceImplementations);

                    break;
                }
                case IPropertySymbol propertySymbol:
                {
                    implicitProperties.Add(propertySymbol);

                    break;
                }
                case IEventSymbol { ExplicitInterfaceImplementations.IsEmpty: false } eventSymbol:
                {
                    explicitMembers.UnionWith(eventSymbol.ExplicitInterfaceImplementations);

                    break;
                }
                case IEventSymbol eventSymbol:
                {
                    implicitEvents.Add(eventSymbol);

                    break;
                }
            }
        }

        return new MemberImplementationIndex(
            implicitMembers: new MemberLookups(
                Methods: ToLookup(implicitMethods, method => GetLookupKey(method, method.Name)),
                Properties: ToLookup(implicitProperties, property => GetLookupKey(property, property.Name)),
                Events: ToLookup(implicitEvents, @event => GetLookupKey(@event, @event.Name))
            ),
            explicitMembers
        );
    }

    public ISymbol? FindImplicit(
        ISymbol symbol,
        string symbolName,
        MethodReturnTypeComparison returnTypeComparison,
        DelegationPropertyAccessors propertyAccessors = DelegationPropertyAccessors.All
    )
    {
        return Find(symbol, symbolName, returnTypeComparison, _implicitMembers, propertyAccessors);
    }

    public bool HasExplicit(ISymbol symbol)
    {
        return _explicitMembers.Contains(symbol);
    }

    private MemberImplementationIndex(MemberLookups implicitMembers, HashSet<ISymbol> explicitMembers)
    {
        _implicitMembers = implicitMembers;
        _explicitMembers = explicitMembers;
    }

    private static ISymbol? Find(
        ISymbol symbol,
        string symbolName,
        MethodReturnTypeComparison returnTypeComparison,
        MemberLookups lookups,
        DelegationPropertyAccessors propertyAccessors = DelegationPropertyAccessors.All
    )
    {
        switch (symbol)
        {
            case IMethodSymbol methodSymbol:
            {
                if (lookups.Methods.TryGetValue(GetLookupKey(methodSymbol, symbolName), out var methods))
                {
                    return methods.FirstOrDefault(candidate =>
                    {
                        return MemberComparisonHelper.MatchesMethodSignature(
                            methodSymbol,
                            symbolName,
                            candidate,
                            returnTypeComparison
                        );
                    });
                }

                break;
            }
            case IPropertySymbol propertySymbol:
            {
                if (lookups.Properties.TryGetValue(GetLookupKey(propertySymbol, symbolName), out var properties))
                {
                    return properties.FirstOrDefault(candidate =>
                    {
                        return MemberComparisonHelper.MatchesPropertySignature(
                            propertySymbol,
                            symbolName,
                            candidate,
                            propertyAccessors
                        );
                    });
                }

                break;
            }
            case IEventSymbol eventSymbol:
            {
                if (lookups.Events.TryGetValue(GetLookupKey(eventSymbol, symbolName), out var events))
                {
                    return events.FirstOrDefault(candidate =>
                    {
                        return MemberComparisonHelper.MatchesEventSignature(eventSymbol, symbolName, candidate);
                    });
                }

                break;
            }
        }

        return null;
    }

    private static MethodLookupKey GetLookupKey(IMethodSymbol methodSymbol, string methodName)
    {
        var parameterHash = 17;
        foreach (var parameterSymbol in methodSymbol.Parameters)
        {
            if (methodSymbol.Arity == 0)
            {
                // 제네릭 메서드의 타입 매개변수는 선언마다 다른 심볼이므로 조회 후 위치를 기준으로 비교한다.
                parameterHash = CombineHash(parameterHash, SymbolEqualityComparer.Default.GetHashCode(parameterSymbol.Type));
            }

            parameterHash = CombineHash(parameterHash, (int)parameterSymbol.RefKind);
            parameterHash = CombineHash(parameterHash, parameterSymbol.IsParams ? 1 : 0);
        }

        return new MethodLookupKey(
            methodName,
            methodSymbol.Arity,
            methodSymbol.Parameters.Length,
            parameterHash
        );
    }

    private static PropertyLookupKey GetLookupKey(IPropertySymbol propertySymbol, string propertyName)
    {
        var signatureHash = SymbolEqualityComparer.Default.GetHashCode(propertySymbol.Type);

        foreach (var parameterSymbol in propertySymbol.Parameters)
        {
            signatureHash = CombineHash(signatureHash, SymbolEqualityComparer.Default.GetHashCode(parameterSymbol.Type));
            signatureHash = CombineHash(signatureHash, (int)parameterSymbol.RefKind);
        }

        return new PropertyLookupKey(propertyName, propertySymbol.Parameters.Length, signatureHash);
    }

    private static EventLookupKey GetLookupKey(IEventSymbol eventSymbol, string eventName)
    {
        return new EventLookupKey(eventName, SymbolEqualityComparer.Default.GetHashCode(eventSymbol.Type));
    }

    private static int CombineHash(int current, int value)
    {
        return unchecked((current * 31) + value);
    }

    private static ImmutableDictionary<TKey, ImmutableArray<TSymbol>> ToLookup<TKey, TSymbol>(
        IEnumerable<TSymbol> symbols,
        Func<TSymbol, TKey> getKey
    ) where TKey : notnull
    {
        return symbols
            .GroupBy(getKey)
            .ToImmutableDictionary(
                keySelector: grouping => grouping.Key,
                elementSelector: grouping => grouping.ToImmutableArray()
            );
    }
}
