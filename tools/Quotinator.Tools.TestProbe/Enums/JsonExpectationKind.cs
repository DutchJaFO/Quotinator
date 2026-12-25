namespace Quotinator.Tools.TestProbe.Enums;

/// <summary>What a <c>json</c> expectation asserts about a field.</summary>
internal enum JsonExpectationKind
{
    /// <summary>The field's value is exactly the expected text (<c>--equals</c>).</summary>
    EqualTo,

    /// <summary>The field is a string containing the text, or an array with an element containing it (<c>--contains</c>).</summary>
    Contains,

    /// <summary>The field exists (<c>--present</c>).</summary>
    Present,

    /// <summary>
    /// The field does not exist at all (<c>--absent</c>). A field present with <c>null</c> does not hold:
    /// a response that omits a field and one that sends it empty are different responses.
    /// </summary>
    Absent,

    /// <summary>The field exists and is not null, an empty string or an empty array (<c>--not-empty</c>).</summary>
    NotEmpty,

    /// <summary>The field is a number greater than the expected number (<c>--greater-than</c>).</summary>
    GreaterThan,

    /// <summary>The field's value is exactly another field's value (<c>--equals-field</c>).</summary>
    EqualToField,

    /// <summary>The field is an array with as many elements as another field's number (<c>--length-equals-field</c>).</summary>
    LengthEqualToField,

    /// <summary>The field is an array with exactly the expected number of elements (<c>--length-equals</c>).</summary>
    LengthEquals,

    /// <summary>
    /// The path is <c>array:field</c>, and that field takes exactly the expected number of distinct values
    /// across the array's elements, every element carrying it (<c>--distinct-length-equals-json</c>).
    /// </summary>
    DistinctLengthEquals,

    /// <summary>
    /// The numbers at a path whose <c>*</c> segments stand for every element or property add up to exactly
    /// the expected number (<c>--sum-equals</c>). A path that reaches no value does not hold: a sum of
    /// nothing is not a zero.
    /// </summary>
    SumEqualTo,

    /// <summary>The same sum is greater than the expected number (<c>--sum-greater-than</c>).</summary>
    SumGreaterThan,

    /// <summary>The field exists and its value is not the expected text (<c>--not-equals-json</c>).</summary>
    NotEqualTo,

    /// <summary>
    /// Every value the path reaches is text holding at least one letter and no upper-case one
    /// (<c>--lower-case</c>). Text without a letter does not hold: it reads the same in either casing, so it
    /// proves nothing about casing.
    /// </summary>
    LowerCase,

    /// <summary>The field is text of exactly the expected number of lines (<c>--line-count</c>).</summary>
    LineCount,
}
