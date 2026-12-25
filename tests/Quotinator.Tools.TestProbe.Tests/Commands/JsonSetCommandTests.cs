using Quotinator.Tools.TestProbe.Commands;

namespace Quotinator.Tools.TestProbe.Tests.Commands;

[TestClass]
public sealed class JsonSetCommandTests
{
    // The export's own shape: a decision nobody has made is left out of the row, not sent as null.
    private const string Rows = """[{"field":"quoteText","decision":"custom","note":null,"count":3},{"field":"quoteText","incomingValue":"Ça <va> & \"bien\""}]""";

    private string _root = string.Empty;
    private string _file = string.Empty;
    private string _out = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "testprobe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _file = Path.Combine(_root, "rows.json");
        _out = Path.Combine(_root, "made", "decided.json");
        File.WriteAllText(_file, Rows);
    }

    [TestCleanup]
    public void DeleteRoot() => Directory.Delete(_root, recursive: true);

    [TestMethod]
    public void JsonSet_ReplacesTheValueAndLeavesTheRest()
    {
        Assert.AreEqual(0, Set("--set", "0.decision=keep").ExitCode);
        AssertOut("--equals", "0.decision=keep", "--equals", "0.field=quoteText", "--equals", "0.count=3", "--equals", "1.incomingValue=Ça <va> & \"bien\"", "--absent", "1.decision");
    }

    [TestMethod]
    public void JsonSet_NullValue_IsReplaced()
    {
        Assert.AreEqual(0, Set("--set", "0.note=seen").ExitCode);
        AssertOut("--equals", "0.note=seen");
    }

    [TestMethod]
    public void JsonSet_PropertyTheObjectDoesNotCarry_IsAddedAndSaidToBe()
    {
        (int exitCode, string output, _) = Set("--set", "1.decision=keep");

        Assert.AreEqual(0, exitCode);
        Assert.Contains("1.decision added", output);
        AssertOut("--equals", "1.decision=keep");
    }

    [TestMethod]
    public void JsonSet_SeveralValues_SetsEach()
    {
        Assert.AreEqual(0, Set("--set", "0.decision=keep", "--set", "1.decision=replace").ExitCode);
        AssertOut("--equals", "0.decision=keep", "--equals", "1.decision=replace");
    }

    [TestMethod]
    public void JsonSet_ValueHoldingAnEqualsSign_IsKeptWhole()
    {
        Assert.AreEqual(0, Set("--set", "0.decision=a=b").ExitCode);
        AssertOut("--equals", "0.decision=a=b");
    }

    [TestMethod]
    public void JsonSet_LeavesTheSourceFileAsItWas()
    {
        Assert.AreEqual(0, Set("--set", "0.decision=keep").ExitCode);
        Assert.AreEqual(Rows, File.ReadAllText(_file));
    }

    [TestMethod]
    [DataRow("7.decision=keep", DisplayName = "an index past the end")]
    [DataRow("0.absent.decision=keep", DisplayName = "an object that is not there")]
    [DataRow("0.field.decision=keep", DisplayName = "a parent that is text")]
    [DataRow("0=keep", DisplayName = "a value that is an object")]
    [DataRow("0.count=4", DisplayName = "a value that is a number")]
    [DataRow("0.decision", DisplayName = "no value")]
    public void JsonSet_PathThatCannotTakeTheText_FailsNamingItAndWritesNothing(string set)
    {
        (int exitCode, _, string error) = Set("--set", set);

        Assert.AreEqual(1, exitCode);
        Assert.Contains(set.Split('=')[0], error);
        Assert.IsFalse(File.Exists(_out));
    }

    [TestMethod]
    public void JsonSet_OneOfSeveralFails_WritesNothing()
    {
        Assert.AreEqual(1, Set("--set", "0.decision=keep", "--set", "7.decision=keep").ExitCode);
        Assert.IsFalse(File.Exists(_out));
    }

    [TestMethod]
    public void JsonSet_WithoutASet_ExitsOneAndWritesNothing()
    {
        Assert.AreEqual(1, Set().ExitCode);
        Assert.IsFalse(File.Exists(_out));
    }

    [TestMethod]
    public void JsonSet_SourceFileMissing_ExitsOne()
        => Assert.AreEqual(1, Run("json-set", "--file", Path.Combine(_root, "absent.json"), "--set", "a=b", "--out", _out).ExitCode);

    [TestMethod]
    public void JsonSet_SourceFileIsNotJson_ExitsOne()
    {
        File.WriteAllText(_file, "<html>");

        Assert.AreEqual(1, Set("--set", "0.decision=keep").ExitCode);
    }

    [TestMethod]
    public void JsonSet_WithoutAnOut_ExitsOne()
        => Assert.AreEqual(1, Run("json-set", "--file", _file, "--set", "0.decision=keep").ExitCode);

    [TestMethod]
    public void JsonSet_UnknownOption_ExitsOneNamingIt()
        => Assert.Contains("--sett", Set("--set", "0.decision=keep", "--sett", "1.decision=keep").Error);

    private void AssertOut(params string[] expectations)
    {
        (int exitCode, _, string error) = Run(["json", "--file", _out, .. expectations]);

        Assert.AreEqual(0, exitCode, error);
    }

    private (int ExitCode, string Output, string Error) Set(params string[] sets)
        => Run(["json-set", "--file", _file, .. sets, "--out", _out]);

    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        using StringReader input = new(string.Empty);
        using StringWriter output = new();
        using StringWriter error = new();

        int exitCode = CommandDispatcher.Run(args, input, output, error);

        return (exitCode, output.ToString(), error.ToString());
    }
}
