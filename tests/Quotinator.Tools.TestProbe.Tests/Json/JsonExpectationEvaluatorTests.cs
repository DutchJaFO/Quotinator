using Quotinator.Tools.TestProbe.Enums;
using Quotinator.Tools.TestProbe.Json;
using Quotinator.Tools.TestProbe.Results;

namespace Quotinator.Tools.TestProbe.Tests.Json;

[TestClass]
public sealed class JsonExpectationEvaluatorTests
{
    private const string Health = """{"status":"unhealthy","reason":"locked","empty":"","list":["one","two"],"none":[],"nothing":null,"count":3}""";
    private const string Page = """{"items":["a","b"],"pageSize":2,"totalCount":2,"other":5}""";

    [TestMethod]
    public void EqualTo_MatchingValue_Holds()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.EqualTo, "status", "unhealthy").Holds);

    [TestMethod]
    public void EqualTo_DifferentValue_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.EqualTo, "status", "healthy").Holds);

    [TestMethod]
    public void EqualTo_DifferentCasing_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.EqualTo, "status", "Unhealthy").Holds);

    [TestMethod]
    public void EqualTo_Number_ComparesItsJsonText()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.EqualTo, "count", "3").Holds);

    [TestMethod]
    public void EqualTo_MissingField_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.EqualTo, "absent", "x").Holds);

    [TestMethod]
    public void EqualToField_SameValues_Holds()
        => Assert.IsTrue(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.EqualToField, "pageSize", "totalCount")]).Holds);

    [TestMethod]
    public void EqualToField_DifferentValues_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.EqualToField, "pageSize", "other")]).Holds);

    [TestMethod]
    public void EqualToField_OtherFieldMissing_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.EqualToField, "pageSize", "absent")]).Holds);

    [TestMethod]
    public void LengthEqualToField_ArrayAsLongAsTheField_Holds()
        => Assert.IsTrue(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.LengthEqualToField, "items", "totalCount")]).Holds);

    [TestMethod]
    public void LengthEqualToField_ArrayOfAnotherLength_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.LengthEqualToField, "items", "other")]).Holds);

    [TestMethod]
    public void LengthEqualToField_NotAnArray_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.LengthEqualToField, "pageSize", "totalCount")]).Holds);

    [TestMethod]
    public void LengthEquals_ArrayOfThatLength_Holds()
        => Assert.IsTrue(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.LengthEquals, "items", "2")]).Holds);

    [TestMethod]
    public void LengthEquals_ObservesTheLengthRatherThanTheArray()
    {
        ExpectationResult result = JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.LengthEquals, "items", "2")]);

        Assert.AreEqual("items has 2 elements", result.Observations[0]);
    }

    [TestMethod]
    public void LengthEqualToField_ObservesTheLengthRatherThanTheArray()
    {
        ExpectationResult result = JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.LengthEqualToField, "items", "totalCount")]);

        Assert.AreEqual("items has 2 elements", result.Observations[0]);
    }

    [TestMethod]
    public void LengthEquals_ArrayOfAnotherLength_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.LengthEquals, "items", "3")]).Holds);

    private const string Bodies = """{"items":[{"body":"one"},{"body":"two"},{"body":"one"}]}""";

    [TestMethod]
    public void DistinctLengthEquals_CountsEachValueOnce_Holds()
        => Assert.IsTrue(JsonExpectationEvaluator.Evaluate(Bodies, [new JsonExpectation(JsonExpectationKind.DistinctLengthEquals, "items:body", "2")]).Holds);

    [TestMethod]
    public void DistinctLengthEquals_RepeatedValueCountedAsTwo_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate(Bodies, [new JsonExpectation(JsonExpectationKind.DistinctLengthEquals, "items:body", "3")]).Holds);

    [TestMethod]
    public void DistinctLengthEquals_ObservesTheDistinctCount()
    {
        ExpectationResult result = JsonExpectationEvaluator.Evaluate(Bodies, [new JsonExpectation(JsonExpectationKind.DistinctLengthEquals, "items:body", "2")]);

        Assert.AreEqual("items:body has 2 distinct values", result.Observations[0]);
    }

    [TestMethod]
    public void DistinctLengthEquals_NotAnArray_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate(Page, [new JsonExpectation(JsonExpectationKind.DistinctLengthEquals, "pageSize:body", "1")]).Holds);

    [TestMethod]
    public void DistinctLengthEquals_ElementWithoutTheField_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate("""{"items":[{"body":"one"},{"other":"x"}]}""", [new JsonExpectation(JsonExpectationKind.DistinctLengthEquals, "items:body", "1")]).Holds);

    // A reseed's response: an array of reports, each holding an object keyed by entity type.
    private const string Reports = """{"reports":[{"entityTypes":{"Quote":{"stale":1,"pending":0},"Source":{"stale":2,"pending":0}}},{"entityTypes":{"Quote":{"stale":4,"pending":0}}}],"empty":[]}""";

    [TestMethod]
    public void SumEqualTo_AddsAcrossArraysAndObjects_Holds()
        => Assert.IsTrue(Sum(Reports, JsonExpectationKind.SumEqualTo, "reports.*.entityTypes.*.stale", "7").Holds);

    [TestMethod]
    public void SumEqualTo_AnotherTotal_Fails()
        => Assert.IsFalse(Sum(Reports, JsonExpectationKind.SumEqualTo, "reports.*.entityTypes.*.stale", "6").Holds);

    [TestMethod]
    public void SumEqualTo_ZeroOverValuesThatAreAllZero_Holds()
        => Assert.IsTrue(Sum(Reports, JsonExpectationKind.SumEqualTo, "reports.*.entityTypes.*.pending", "0").Holds);

    [TestMethod]
    public void SumEqualTo_ZeroOverNothing_Fails()
        => Assert.IsFalse(Sum(Reports, JsonExpectationKind.SumEqualTo, "empty.*.stale", "0").Holds);

    [TestMethod]
    public void SumEqualTo_ElementWithoutTheField_Fails()
        => Assert.IsFalse(Sum("""{"items":[{"n":1},{"other":2}]}""", JsonExpectationKind.SumEqualTo, "items.*.n", "1").Holds);

    [TestMethod]
    public void SumEqualTo_ValueThatIsNotANumber_Fails()
        => Assert.IsFalse(Sum("""{"items":[{"n":1},{"n":"2"}]}""", JsonExpectationKind.SumEqualTo, "items.*.n", "3").Holds);

    [TestMethod]
    public void SumEqualTo_MissingPath_Fails()
        => Assert.IsFalse(Sum(Reports, JsonExpectationKind.SumEqualTo, "absent.*.stale", "0").Holds);

    [TestMethod]
    public void SumEqualTo_ObservesTheSumAndHowManyValuesItAdded()
        => Assert.AreEqual(
            "reports.*.entityTypes.*.stale sums to 7 over 3 values",
            Sum(Reports, JsonExpectationKind.SumEqualTo, "reports.*.entityTypes.*.stale", "7").Observations[0]);

    [TestMethod]
    public void SumGreaterThan_LargerSum_Holds()
        => Assert.IsTrue(Sum(Reports, JsonExpectationKind.SumGreaterThan, "reports.*.entityTypes.*.stale", "0").Holds);

    [TestMethod]
    public void SumGreaterThan_EqualSum_Fails()
        => Assert.IsFalse(Sum(Reports, JsonExpectationKind.SumGreaterThan, "reports.*.entityTypes.*.stale", "7").Holds);

    [TestMethod]
    public void SumGreaterThan_OverNothing_Fails()
        => Assert.IsFalse(Sum(Reports, JsonExpectationKind.SumGreaterThan, "empty.*.stale", "-1").Holds);

    private static ExpectationResult Sum(string json, JsonExpectationKind kind, string path, string value)
        => JsonExpectationEvaluator.Evaluate(json, [new JsonExpectation(kind, path, value)]);

    [TestMethod]
    public void NotEqualTo_DifferentValue_Holds()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.NotEqualTo, "status", "healthy").Holds);

    [TestMethod]
    public void NotEqualTo_SameValue_FailsSayingSo()
        => Assert.AreEqual("status: expected a value other than 'unhealthy', got: status = unhealthy", Evaluate(JsonExpectationKind.NotEqualTo, "status", "unhealthy").Failures.Single());

    [TestMethod]
    public void NotEqualTo_MissingField_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.NotEqualTo, "absent", "healthy").Holds);

    private const string Ids = """{"id":"ab12-cd34","upper":"AB12-cd34","digits":"1234","ids":["ab12","cd34"],"mixed":["ab12","CD34"],"none":[],"nothing":null}""";

    [TestMethod]
    [DataRow("id")]
    [DataRow("ids.*", DisplayName = "every element of an array")]
    public void LowerCase_LowerCaseText_Holds(string path)
        => Assert.IsTrue(Lower(path).Holds);

    [TestMethod]
    [DataRow("upper", DisplayName = "one upper-case letter")]
    [DataRow("mixed.*", DisplayName = "one element of several")]
    [DataRow("digits", DisplayName = "no letter to tell the casing by")]
    [DataRow("nothing", DisplayName = "null")]
    [DataRow("none.*", DisplayName = "an array with nothing in it")]
    [DataRow("ids", DisplayName = "an array rather than its elements")]
    [DataRow("absent", DisplayName = "a missing path")]
    public void LowerCase_AnythingElse_FailsNamingThePath(string path)
        => Assert.StartsWith($"{path}: expected", Lower(path).Failures.Single());

    [TestMethod]
    public void LowerCase_ObservesEveryValueItRead()
        => Assert.AreEqual("mixed.* = ab12, CD34", Lower("mixed.*").Observations[0]);

    private static ExpectationResult Lower(string path)
        => JsonExpectationEvaluator.Evaluate(Ids, [new JsonExpectation(JsonExpectationKind.LowerCase, path, null)]);

    private const string Texts = """{"four":"one\ntwo\n\nfour","windows":"one\r\ntwo","one":"one","empty":"","number":4}""";

    [TestMethod]
    [DataRow("four", "4", DisplayName = "a blank line counts")]
    [DataRow("windows", "2")]
    [DataRow("one", "1")]
    [DataRow("empty", "0", DisplayName = "empty text has no line")]
    public void LineCount_TextOfThatManyLines_Holds(string path, string count)
        => Assert.IsTrue(CountLines(path, count).Holds);

    [TestMethod]
    [DataRow("four", "3")]
    [DataRow("one", "4")]
    [DataRow("empty", "1")]
    [DataRow("number", "1", DisplayName = "not text")]
    [DataRow("absent", "1", DisplayName = "a missing path")]
    public void LineCount_AnythingElse_Fails(string path, string count)
        => Assert.IsFalse(CountLines(path, count).Holds);

    [TestMethod]
    public void LineCount_ObservesTheCountRatherThanTheText()
        => Assert.AreEqual("four has 4 lines", CountLines("four", "4").Observations[0]);

    private static ExpectationResult CountLines(string path, string count)
        => JsonExpectationEvaluator.Evaluate(Texts, [new JsonExpectation(JsonExpectationKind.LineCount, path, count)]);

    [TestMethod]
    public void Contains_StringContainingText_Holds()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.Contains, "reason", "lock").Holds);

    [TestMethod]
    public void Contains_StringWithoutText_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.Contains, "reason", "corrupt").Holds);

    [TestMethod]
    public void Contains_ArrayWithAnElementContainingText_Holds()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.Contains, "list", "tw").Holds);

    [TestMethod]
    public void Contains_ArrayWithoutSuchElement_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.Contains, "list", "three").Holds);

    [TestMethod]
    public void Present_ExistingField_Holds()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.Present, "nothing", null).Holds);

    [TestMethod]
    public void Present_MissingField_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.Present, "absent", null).Holds);

    [TestMethod]
    public void Absent_MissingField_Holds()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.Absent, "absent", null).Holds);

    [TestMethod]
    public void Absent_ExistingField_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.Absent, "status", null).Holds);

    [TestMethod]
    public void Absent_NullField_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.Absent, "nothing", null).Holds);

    [TestMethod]
    public void Absent_MissingField_IsObservedAsAbsent()
        => Assert.Contains(line => line == "absent is absent", Evaluate(JsonExpectationKind.Absent, "absent", null).Observations);

    [TestMethod]
    public void NotEmpty_NonEmptyString_Holds()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.NotEmpty, "reason", null).Holds);

    [TestMethod]
    public void NotEmpty_EmptyString_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.NotEmpty, "empty", null).Holds);

    [TestMethod]
    public void NotEmpty_WhitespaceString_Fails()
    {
        ExpectationResult result = JsonExpectationEvaluator.Evaluate(
            """{"reason":"  "}""", [new JsonExpectation(JsonExpectationKind.NotEmpty, "reason", null)]);

        Assert.IsFalse(result.Holds);
    }

    [TestMethod]
    public void NotEmpty_EmptyArray_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.NotEmpty, "none", null).Holds);

    [TestMethod]
    public void NotEmpty_Null_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.NotEmpty, "nothing", null).Holds);

    [TestMethod]
    public void NotEmpty_MissingField_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.NotEmpty, "absent", null).Holds);

    [TestMethod]
    public void GreaterThan_LargerNumber_Holds()
        => Assert.IsTrue(Evaluate(JsonExpectationKind.GreaterThan, "count", "0").Holds);

    [TestMethod]
    public void GreaterThan_EqualNumber_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.GreaterThan, "count", "3").Holds);

    [TestMethod]
    public void GreaterThan_String_Fails()
        => Assert.IsFalse(Evaluate(JsonExpectationKind.GreaterThan, "status", "0").Holds);

    [TestMethod]
    public void Evaluate_OneOfSeveralFails_ReportsOnlyThatFailure()
    {
        ExpectationResult result = JsonExpectationEvaluator.Evaluate(Health,
        [
            new JsonExpectation(JsonExpectationKind.EqualTo, "status", "unhealthy"),
            new JsonExpectation(JsonExpectationKind.Present, "absent", null),
        ]);

        Assert.HasCount(1, result.Failures);
    }

    [TestMethod]
    public void Evaluate_Failure_NamesThePath()
        => Assert.Contains("status", Evaluate(JsonExpectationKind.EqualTo, "status", "healthy").Failures[0]);

    [TestMethod]
    public void Evaluate_ObservesTheFieldValue()
        => Assert.Contains(line => line.Contains("locked"), Evaluate(JsonExpectationKind.Present, "reason", null).Observations);

    [TestMethod]
    public void Evaluate_TextThatIsNotJson_Fails()
    {
        ExpectationResult result = JsonExpectationEvaluator.Evaluate(
            "<html>", [new JsonExpectation(JsonExpectationKind.Present, "status", null)]);

        Assert.IsFalse(result.Holds);
    }

    [TestMethod]
    public void Evaluate_NoExpectations_Fails()
        => Assert.IsFalse(JsonExpectationEvaluator.Evaluate(Health, []).Holds);

    private static ExpectationResult Evaluate(JsonExpectationKind kind, string path, string? value)
        => JsonExpectationEvaluator.Evaluate(Health, [new JsonExpectation(kind, path, value)]);
}
