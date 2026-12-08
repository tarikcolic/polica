namespace Market.Domain.Common;

/// <summary>
/// Polica (#12): thrown by a Domain entity when a method is called in a state that does not allow it, e.g. sending a
/// purchase order that is already sent, or editing one that is no longer a draft.
/// </summary>
/// <remarks>
/// Why a Domain exception and not MarketBusinessRuleException: the Domain project references no other project
/// (Clean Architecture: the innermost layer depends on nothing), so it cannot see the Application layer's exceptions.
/// MarketExceptionHandler (Infrastructure) maps this one to HTTP 409 "entity.error", exactly like
/// MarketBusinessRuleException: the request was well-formed, but it conflicts with the current state of the data.
///
/// The message goes to the client as it is (ErrorDto.Message), so it is written in Bosnian, like the handler messages.
/// The validators and handlers check most rules first and return friendlier field errors; this exception is the last
/// guard inside the entity itself, so no code path (handler, seeder, a later issue) can skip a rule.
/// </remarks>
public sealed class MarketDomainException : Exception
{
    public MarketDomainException(string message) : base(message) { }
}
