namespace Quotinator.Data.Tests.Enums;

/// <summary>
/// An enum-typed property type for <c>SqlTextCaseGuardTests</c>' fixture entity: lets the test confirm
/// <c>SqlTextCaseGuard.DiscoverTextColumnNames</c> excludes enum-backed properties.
/// </summary>
internal enum FakeEnum
{
    /// <summary>First member.</summary>
    A,

    /// <summary>Second member.</summary>
    B,
}
