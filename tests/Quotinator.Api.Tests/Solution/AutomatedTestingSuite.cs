using System.Globalization;
using System.Text.RegularExpressions;

namespace Quotinator.Api.Tests.Solution;

/// <summary>One T2 test document, as a rule reads it.</summary>
/// <param name="Path">
/// The path the index links to: forward slashes, relative to <c>docs/automated-testing/</c>.
/// </param>
/// <param name="Text">The document's whole text.</param>
internal sealed record SuiteDocument(string Path, string Text);

/// <summary>
/// One element of the index's document template: a header field such as <c>**Smoke:**</c>, or a
/// section heading such as <c>## Canary</c>.
/// </summary>
/// <param name="Text">The literal a document must carry.</param>
/// <param name="IsSection">
/// True for a section heading, false for a header field. Only sections carry an order.
/// </param>
/// <param name="Optional">
/// True where the template marks the element with its "only when it applies" note, as the
/// exclusions section is.
/// </param>
internal sealed record TemplateElement(string Text, bool IsSection, bool Optional);

/// <summary>A fenced code block, as the markdown scanner found it.</summary>
/// <param name="Language">The opening fence's info string, empty where it names none.</param>
/// <param name="FirstLineNumber">The 1-based number of the block's first content line.</param>
/// <param name="Lines">The block's content, both fence lines excluded.</param>
/// <param name="IsClosed">False where no closing fence appears before the end of the document.</param>
internal sealed record FencedBlock(string Language, int FirstLineNumber, List<string> Lines, bool IsClosed);

/// <summary>
/// The rules the T2 suite's documents are held to, each taking the documents and the template to check
/// them against rather than reading the repository for itself.
/// </summary>
/// <remarks>
/// Every rule here is a function from a document set to the failures in it, so a test states a scenario
/// and asserts the outcome. Reading <c>docs/automated-testing/</c> is the live check that the suite as
/// it stands complies, and stays in <see cref="RepositoryStructureTests"/>: it can report on today's
/// content, but it cannot establish what a rule does with a shape the tree does not happen to contain,
/// and a rule that examined nothing produces the same green as a rule that held. See #339 step 13.
/// </remarks>
internal static partial class AutomatedTestingSuite
{
    /// <summary>
    /// What every rule reports when handed no documents at all. The empty document set is a failure in
    /// its own right: a rule that examined nothing returns no failures, which reads exactly like the
    /// rule holding. Zero documents *of a kind* is a separate question, and each rule answers that one
    /// for itself.
    /// </summary>
    internal const string NoDocumentsSupplied =
        "no documents were supplied, so this rule examined nothing";

    /// <summary>What a template-driven rule reports when the template defines nothing of its kind.</summary>
    internal const string NoTemplateSupplied =
        "the document template defines no element of this kind, so there was nothing to check against";

    /// <summary>The line a non-deterministic document names its variable on.</summary>
    internal const string WhatVariesLine = "**What varies:**";

    /// <summary>The note the template marks an optional element with.</summary>
    internal const string OptionalMarker = "only when it applies";

    /// <summary>The index heading the document template sits under.</summary>
    internal const string DocumentTemplateHeading = "## Document template";

    /// <summary>The name of the header that once excused a step until another issue landed (#503).</summary>
    internal const string FullyGreenAfterName = "Fully green after";

    /// <summary>
    /// The words the suite has used to excuse a failing step, each one found in a document before #503
    /// removed it: a step told to carry on past a failure, a value printed rather than asserted, a
    /// reading called inconclusive, a failure expected until another issue lands.
    /// </summary>
    internal static readonly string[] ExcusePhrases =
        ["carry on", "continue", "record it", "known issue", "known failure", "not asserted", "inconclusive", "fails until"];

    #region Rules

    /// <summary>
    /// The elements of the template that a document does not carry, plus any document with no title.
    /// </summary>
    /// <param name="documents">The documents to check.</param>
    /// <param name="template">The template they are held to.</param>
    /// <returns>One line per missing element, ordered.</returns>
    public static List<string> MissingTemplateElements(
        IReadOnlyList<SuiteDocument> documents,
        IReadOnlyList<TemplateElement> template)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        List<TemplateElement> required = [.. template.Where(e => !e.Optional)];

        if (required.Count == 0)
            return [NoTemplateSupplied];

        List<string> failures = [];

        foreach (SuiteDocument document in documents)
        {
            List<string> headings = SectionHeadings(document.Text);

            if (!DocumentTitle().IsMatch(document.Text))
                failures.Add($"{document.Path}: no '# ' title line");

            foreach (TemplateElement element in required.Where(e => !Carries(document.Text, headings, e)))
                failures.Add($"{document.Path}: missing '{element.Text}'");
        }

        return [.. failures.Order()];
    }

    /// <summary>
    /// The documents whose sections do not appear in the order the template states them.
    /// </summary>
    /// <param name="documents">The documents to check.</param>
    /// <param name="template">The template whose section order they are held to.</param>
    /// <returns>One line per document, giving its own order, ordered by path.</returns>
    public static List<string> SectionsOutOfTemplateOrder(
        IReadOnlyList<SuiteDocument> documents,
        IReadOnlyList<TemplateElement> template)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        List<string> order = [.. template.Where(e => e.IsSection).Select(e => e.Text)];

        if (order.Count == 0)
            return [NoTemplateSupplied];

        List<string> failures = [];

        foreach (SuiteDocument document in documents)
        {
            List<string> asWritten = [.. SectionHeadings(document.Text).Where(order.Contains)];
            List<string> asTemplated = [.. order.Where(asWritten.Contains)];

            if (!asWritten.SequenceEqual(asTemplated))
                failures.Add($"{document.Path}: {string.Join(" | ", asWritten)}");
        }

        return [.. failures.Order()];
    }

    /// <summary>
    /// The sections documents carry that the template does not define.
    /// </summary>
    /// <param name="documents">The documents to check.</param>
    /// <param name="template">The template that defines which sections exist.</param>
    /// <returns>One line per undefined section, ordered.</returns>
    public static List<string> SectionsTheTemplateDoesNotDefine(
        IReadOnlyList<SuiteDocument> documents,
        IReadOnlyList<TemplateElement> template)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        HashSet<string> defined = [.. template.Where(e => e.IsSection).Select(e => e.Text)];

        if (defined.Count == 0)
            return [NoTemplateSupplied];

        List<string> failures = [];

        foreach (SuiteDocument document in documents)
        {
            failures.AddRange(SectionHeadings(document.Text)
                .Where(h => !defined.Contains(h))
                .Select(h => $"{document.Path}: '{h}'"));
        }

        return [.. failures.Order()];
    }

    /// <summary>
    /// The documents whose Observed effect neither records a measurement nor appears on the index's
    /// awaiting-measurement list, so a description could be read as evidence.
    /// </summary>
    /// <param name="documents">The documents to check.</param>
    /// <param name="awaiting">The awaiting-measurement rows, by document path.</param>
    /// <returns>One line per document, ordered.</returns>
    public static List<string> EffectsNeitherMeasuredNorAwaiting(
        IReadOnlyList<SuiteDocument> documents,
        IReadOnlyDictionary<string, string> awaiting)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        return
        [
            .. documents
                .Where(d => !RecordsAMeasurement(d.Text) && !awaiting.ContainsKey(d.Path))
                .Select(d => $"{d.Path}: no '**Measured <date>**' marker, and not listed as awaiting one")
                .Order()
        ];
    }

    /// <summary>
    /// Where the awaiting-measurement list and the documents' own sections disagree: a row whose
    /// document has since been measured, a row naming no document at all, an unmeasured document with
    /// no row, and a row that names no quantity to read.
    /// </summary>
    /// <param name="documents">The documents the list describes.</param>
    /// <param name="awaiting">The awaiting-measurement rows, by document path.</param>
    /// <returns>One line per disagreement, ordered.</returns>
    public static List<string> AwaitingListDisagreements(
        IReadOnlyList<SuiteDocument> documents,
        IReadOnlyDictionary<string, string> awaiting)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        HashSet<string> known = [.. documents.Select(d => d.Path)];
        HashSet<string> unmeasured =
            [.. documents.Where(d => !RecordsAMeasurement(d.Text)).Select(d => d.Path)];

        List<string> failures = [];

        foreach (string row in awaiting.Keys.Where(k => !known.Contains(k)))
            failures.Add($"{row}: listed as awaiting measurement, but no such document exists");

        foreach (string row in awaiting.Keys.Where(k => known.Contains(k) && !unmeasured.Contains(k)))
            failures.Add($"{row}: listed as awaiting measurement, but its section now records one");

        foreach (string path in unmeasured.Where(p => !awaiting.ContainsKey(p)))
            failures.Add($"{path}: carries no measurement and is not listed");

        foreach (KeyValuePair<string, string> row in awaiting.Where(r => r.Value.Trim().Length == 0))
            failures.Add($"{row.Key}: listed, but says nothing about what its next run must measure");

        return [.. failures.Order()];
    }

    /// <summary>
    /// The documents carrying no <c>Deterministic:</c> field, so nothing says whether their result
    /// moves between runs.
    /// </summary>
    /// <param name="documents">The documents to check.</param>
    /// <returns>One line per document, ordered.</returns>
    public static List<string> DocumentsNotDeclaringDeterminism(IReadOnlyList<SuiteDocument> documents)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        return
        [
            .. documents
                .Where(d => !DeterminismDeclaration().IsMatch(d.Text))
                .Select(d => $"{d.Path}: no '**Deterministic:** yes' or '**Deterministic:** no' field")
                .Order()
        ];
    }

    /// <summary>
    /// The documents that declare themselves non-deterministic without naming what varies.
    /// </summary>
    /// <remarks>
    /// A set in which every document is deterministic has nothing to report and returns no failures:
    /// that state is legitimate, and was the live one when this rule was written. An empty set is a
    /// different answer, because those two are the shapes that produced the same green and let this
    /// rule ship having inspected nothing. See #339 step 13.
    /// </remarks>
    /// <param name="documents">The documents to check.</param>
    /// <returns>One line per document, ordered.</returns>
    public static List<string> NonDeterministicDocumentsNotNamingWhatVaries(
        IReadOnlyList<SuiteDocument> documents)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        List<string> failures = [];

        foreach (SuiteDocument document in documents)
        {
            Match declared = DeterminismDeclaration().Match(document.Text);

            if (!declared.Success
                || !declared.Groups["answer"].Value.Equals("no", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Match section = DeterminismSection().Match(document.Text);

            if (!section.Success
                || !section.Groups["body"].Value.Contains(WhatVariesLine, StringComparison.Ordinal))
            {
                failures.Add(
                    $"{document.Path}: declares itself non-deterministic, with no '{WhatVariesLine}' line");
            }
        }

        return [.. failures.Order()];
    }

    /// <summary>
    /// The fenced code blocks that name a shell, PowerShell included, and the shell logic inside a fence
    /// of any label.
    /// </summary>
    /// <remarks>
    /// ADR 010: a step is a single command, and any logic beyond that is C#. A fence that names a shell
    /// invites that shell's variables and pipes, so commands are written in an unlabelled fence.
    /// </remarks>
    /// <param name="documents">The documents to check, the index included.</param>
    /// <returns>One line per finding, ordered.</returns>
    public static List<string> CodeBlocksThatCarryAShell(IReadOnlyList<SuiteDocument> documents)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        List<string> failures = [];

        foreach (SuiteDocument document in documents)
        {
            foreach (FencedBlock block in FencedBlocks(Lines(document.Text)))
            {
                int fenceLine = block.FirstLineNumber - 1;

                if (!block.IsClosed)
                {
                    failures.Add($"{document.Path}:{fenceLine}: fenced block is never closed");
                    continue;
                }

                if (ShellFenceLanguages.Contains(block.Language))
                {
                    failures.Add(
                        $"{document.Path}:{fenceLine}: fence names {block.Language}; write single commands in an unlabelled fence");
                }

                failures.AddRange(ShellLogic(document.Path, block));
            }
        }

        return [.. failures.Order()];
    }

    /// <summary>
    /// Every line that names the <c>Fully green after</c> header, in a field, in prose or in a sample.
    /// </summary>
    /// <remarks>
    /// The header excused named steps until another issue landed, and ADR 029 removed it: a red step is
    /// red. Any mention is reported, not only the field itself, because a document that refers to "the
    /// field" still describes an excuse, and the index's template carried the field as a sample line.
    /// </remarks>
    /// <param name="documents">The documents to check, the index included.</param>
    /// <returns>One line per mention, ordered.</returns>
    public static List<string> MentionsOfFullyGreenAfter(IReadOnlyList<SuiteDocument> documents)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        List<string> failures = [];

        foreach (SuiteDocument document in documents)
        {
            List<string> lines = Lines(document.Text);

            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Contains(FullyGreenAfterName, StringComparison.OrdinalIgnoreCase))
                    failures.Add($"{document.Path}:{i + 1}: names '{FullyGreenAfterName}'");
            }
        }

        return [.. failures.Order()];
    }

    /// <summary>
    /// Every <c>Expected</c> and <c>On failure</c> paragraph that excuses a failing step, by any of
    /// <see cref="ExcusePhrases"/>.
    /// </summary>
    /// <remarks>
    /// ADR 029: a T2 result is reported as it read. Both paragraphs are read because the suite has
    /// excused a step in each: an <c>On failure</c> note telling the reader to record a known failure and
    /// carry on, and an <c>Expected</c> paragraph saying a status is printed rather than asserted. A
    /// paragraph runs from its label to the next blank line, heading, fence or label. Phrases match as
    /// whole words, so <c>continues</c> or <c>records its</c> is not read as an excuse.
    /// </remarks>
    /// <param name="documents">The documents to check.</param>
    /// <returns>One line per excuse, ordered.</returns>
    public static List<string> StepsThatExcuseAFailure(IReadOnlyList<SuiteDocument> documents)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        List<string> failures = [];

        foreach (SuiteDocument document in documents)
        {
            string step = "?";
            int previousNumber = 0;
            bool inParagraph = false;

            foreach ((int number, string text) in ProseLines(Lines(document.Text)))
            {
                bool adjacent = number == previousNumber + 1;
                previousNumber = number;

                Match stepHeading = StepHeading().Match(text);

                if (stepHeading.Success)
                {
                    step = stepHeading.Groups["number"].Value;
                    inParagraph = false;
                    continue;
                }

                if (ExcusableLabel().IsMatch(text))
                    inParagraph = true;
                else if (!adjacent || text.Trim().Length == 0 || text.StartsWith('#') || ParagraphLabel().IsMatch(text))
                    inParagraph = false;

                if (!inParagraph)
                    continue;

                foreach (string phrase in ExcusePhrases)
                {
                    if (ContainsWholeWords(text, phrase))
                        failures.Add($"{document.Path}:{number}: step {step} excuses a failure: '{phrase}'");
                }
            }
        }

        return [.. failures.Order()];
    }

    /// <summary>
    /// The step headings in a document's <c>## Steps</c> section that are not whole numbers counting up
    /// from 1, as the index's template numbers them.
    /// </summary>
    /// <remarks>
    /// #503 found <c>### 6b.</c> in <c>backup/08</c>: a step inserted after step 6 without renumbering the
    /// steps after it, which reads as though a step 6a existed and was skipped. A heading the step pattern
    /// cannot read is reported as written, once, and does not count as a step, so the step after it is
    /// not reported a second time; a readable one is reported when its number is not one more than the
    /// step before it.
    /// </remarks>
    /// <param name="documents">The documents to check.</param>
    /// <returns>One line per heading out of sequence, ordered.</returns>
    public static List<string> StepsNotNumberedConsecutively(IReadOnlyList<SuiteDocument> documents)
    {
        if (documents.Count == 0)
            return [NoDocumentsSupplied];

        List<string> failures = [];

        foreach (SuiteDocument document in documents)
        {
            bool inSteps = false;
            int expected = 1;

            foreach ((int number, string text) in ProseLines(Lines(document.Text)))
            {
                if (SectionHeading().IsMatch(text))
                {
                    inSteps = text.TrimEnd() == "## Steps";
                    continue;
                }

                if (!inSteps || !text.StartsWith("### ", StringComparison.Ordinal))
                    continue;

                Match stepHeading = StepHeading().Match(text);

                if (!stepHeading.Success)
                {
                    failures.Add($"{document.Path}:{number}: '{text.TrimEnd()}' is not numbered '### <n>. '");
                    continue;
                }

                int stepNumber = int.Parse(stepHeading.Groups["number"].Value, CultureInfo.InvariantCulture);

                if (stepNumber != expected)
                    failures.Add($"{document.Path}:{number}: step {stepNumber} where step {expected} belongs");

                expected = stepNumber + 1;
            }
        }

        return [.. failures.Order()];
    }

    #endregion

    #region Reading a document

    /// <summary>The text's lines, carriage returns stripped, so no rule has to allow for one.</summary>
    /// <param name="text">The text to split.</param>
    /// <returns>The lines, in order.</returns>
    public static List<string> Lines(string text) => [.. text.Split('\n').Select(l => l.TrimEnd('\r'))];

    /// <summary>
    /// A document's own <c>## </c> headings, in order, ignoring any inside a fenced code block so a
    /// heading in sample output is not read as a section of the document.
    /// </summary>
    /// <param name="documentText">The document's text.</param>
    /// <returns>The headings, each as written.</returns>
    public static List<string> SectionHeadings(string documentText) =>
    [
        .. ProseLines(Lines(documentText))
            .Select(l => l.Text.TrimEnd())
            .Where(l => SectionHeading().IsMatch(l))
    ];

    /// <summary>Every fenced code block in the document, in order.</summary>
    /// <param name="lines">The document's lines.</param>
    /// <returns>The blocks, in the order they open.</returns>
    public static List<FencedBlock> FencedBlocks(IReadOnlyList<string> lines) =>
    [
        .. FenceSpans(lines).Select(span => new FencedBlock(
            span.Language,
            span.Open + 2,
            [.. lines.Take(span.Close < 0 ? lines.Count : span.Close).Skip(span.Open + 1)],
            span.Close >= 0))
    ];

    /// <summary>
    /// The lines outside every fenced code block, with their 1-based numbers.
    /// </summary>
    /// <param name="lines">The document's lines.</param>
    /// <returns>The prose lines, in order.</returns>
    public static List<(int Number, string Text)> ProseLines(IReadOnlyList<string> lines)
    {
        bool[] fenced = new bool[lines.Count];

        foreach ((int open, int close, string _) in FenceSpans(lines))
        {
            for (int i = open; i <= (close < 0 ? lines.Count - 1 : close); i++)
                fenced[i] = true;
        }

        List<(int Number, string Text)> prose = [];

        for (int i = 0; i < lines.Count; i++)
        {
            if (!fenced[i])
                prose.Add((i + 1, lines[i]));
        }

        return prose;
    }

    /// <summary>
    /// True when the document's Observed effect section records a measurement, in the one marker
    /// spelling the index defines.
    /// </summary>
    /// <param name="documentText">The document's text.</param>
    /// <returns>True when the section carries the marker.</returns>
    public static bool RecordsAMeasurement(string documentText)
    {
        Match section = ObservedEffectSection().Match(documentText);

        return section.Success && MeasurementMarker().IsMatch(section.Groups["body"].Value);
    }

    #endregion

    #region Reading the index

    /// <summary>
    /// The elements the index's document template defines, in the order it states them.
    /// </summary>
    /// <remarks>
    /// Read from the index rather than hardcoded, so adding a section to the template is what makes it
    /// required of every document, and the template cannot drift from its own guard.
    /// </remarks>
    /// <param name="indexText">The index's text.</param>
    /// <returns>The elements, in template order; empty where the index defines no template.</returns>
    public static List<TemplateElement> TemplateElements(string indexText)
    {
        List<TemplateElement> elements = [];

        foreach (string line in DocumentTemplateBlock(indexText))
        {
            bool optional = line.Contains(OptionalMarker, StringComparison.Ordinal);

            Match field = TemplateHeaderField().Match(line);

            if (field.Success)
            {
                elements.Add(new($"**{field.Groups["name"].Value.Trim()}:**", false, optional));
                continue;
            }

            Match section = SectionHeading().Match(line);

            if (section.Success)
            {
                // The optional marker trails the heading text, so it is not part of the name.
                string name = section.Groups["name"].Value.Split('←')[0].Trim();
                elements.Add(new($"## {name}", true, optional));
            }
        }

        return elements;
    }

    /// <summary>
    /// The lines of the fenced sample under the index's <c>## Document template</c> heading.
    /// </summary>
    /// <remarks>
    /// The sample carries a fence of its own, so it is written as a four-backtick block: three
    /// backticks would be ended by the inner fence's own closing line, which is both the CommonMark
    /// rule and how the block renders.
    /// </remarks>
    /// <param name="indexText">The index's text.</param>
    /// <returns>
    /// The sample's lines, the inner fence included as content; empty where the index carries no such
    /// section, or leaves the block open.
    /// </returns>
    public static List<string> DocumentTemplateBlock(string indexText)
    {
        List<string> lines = Lines(indexText);
        int heading = lines.FindIndex(l => l == DocumentTemplateHeading);

        if (heading < 0)
            return [];

        List<string> fromHeading = [.. lines.Skip(heading)];

        return FencedBlocks(fromHeading)
            .FirstOrDefault(b => b.IsClosed && b.Language == "markdown")
            ?.Lines ?? [];
    }

    /// <summary>
    /// The index's awaiting-measurement rows: document path to the quantity its next run must read.
    /// </summary>
    /// <param name="indexText">The index's text.</param>
    /// <returns>The rows; empty where the index carries no such section.</returns>
    public static Dictionary<string, string> AwaitingMeasurementRows(string indexText)
    {
        Match section = AwaitingMeasurementSection().Match(indexText);

        if (!section.Success)
            return [];

        Dictionary<string, string> rows = [];

        foreach (string line in Lines(section.Value).Where(l => l.StartsWith('|')))
        {
            Match link = MarkdownLinkTarget().Match(line);

            if (!link.Success)
                continue;

            string[] cells = line.Trim('|').Split('|');

            if (cells.Length < 2)
                continue;

            rows[link.Groups["target"].Value] = cells[1];
        }

        return rows;
    }

    #endregion

    #region Shell constructs

    /// <summary>Fence languages that name a shell. No step is written in one.</summary>
    internal static readonly HashSet<string> ShellFenceLanguages =
        [with(StringComparer.OrdinalIgnoreCase), "powershell", "pwsh", "ps1", "bash", "sh", "shell", "zsh"];

    /// <summary>
    /// Each entry pairs a Unix shell construct with the suite's own way to do the same, so a failure tells
    /// the reader the fix rather than only the fault.
    /// </summary>
    private static readonly (string Construct, string Instead)[] UnixOnlyShellConstructs =
    [
        ("MSYS_NO_PATHCONV", "nothing: it is a Git Bash workaround with nothing to work around here"),
        ("/dev/null",        "the command without the redirect"),
        ("curl ",            "scripts/testing/http.csx"),
        ("curl.exe",         "scripts/testing/http.csx"),
        ("grep",             "TestProbe json on a saved response, or TestProbe log for a container's log"),
        ("cut -d",           "TestProbe json with the field's path"),
        ("wc -l",            "TestProbe json --length-equals or --line-count"),
        ("; do",             "one command per line, or a TestProbe option that repeats"),
        ("; done",           "one command per line, or a TestProbe option that repeats"),
        ("<<'",              "a committed fixture file"),
    ];

    /// <summary>
    /// Constructs recognised only where a command can begin, because their spelling also occurs inside
    /// ordinary text. Matching anywhere would flag <c># Wait until the app is healthy</c> as a shell
    /// loop and <c>isDismissed </c> as <c>sed</c>, both measured, and a guard that fires on prose gets
    /// worked around rather than obeyed.
    /// </summary>
    private static readonly (string Construct, string Instead)[] UnixOnlyShellCommands =
    [
        ("until", "http.csx --wait-for, or TestProbe wait-field"),
        ("export", "docker run -e NAME=value on the command that needs it"),
        ("sed", "nothing: ADR 010 forbids it outright"),
        ("awk", "nothing: ADR 010 forbids it outright"),
    ];

    /// <summary>
    /// The shell logic in a fence, whatever its label. A <c>sh -c</c> command runs its payload inside a
    /// Linux container, so the Unix forms in it are correct rather than left over; only that line is
    /// exempt, since a step's commands are one per line and the ones around it run outside the container.
    /// </summary>
    /// <param name="path">The document's path, for the failure line.</param>
    /// <param name="block">The fence to read.</param>
    /// <returns>One line per construct found.</returns>
    private static IEnumerable<string> ShellLogic(string path, FencedBlock block)
    {
        for (int i = 0; i < block.Lines.Count; i++)
        {
            if (block.Lines[i].Contains("sh -c", StringComparison.Ordinal))
                continue;

            int number = block.FirstLineNumber + i;

            foreach ((string construct, string instead) in UnixOnlyShellConstructs)
            {
                if (block.Lines[i].Contains(construct, StringComparison.Ordinal))
                    yield return $"{path}:{number}: `{construct.Trim()}` is shell logic; use {instead}";
            }

            string command = block.Lines[i].TrimStart();

            foreach ((string construct, string instead) in UnixOnlyShellCommands)
            {
                if (command.StartsWith($"{construct} ", StringComparison.Ordinal))
                    yield return $"{path}:{number}: `{construct}` is shell logic; use {instead}";
            }

            // A page script's loop opens a parenthesis where bash's names a variable, so only the bash form
            // is a finding.
            if (command.StartsWith("for ", StringComparison.Ordinal)
                && !command.StartsWith("for (", StringComparison.Ordinal))
            {
                yield return $"{path}:{number}: bash `for ... in` is shell logic; use one command per line, or a TestProbe option that repeats";
            }

            // Windows PowerShell 5.1 gives a single PSCustomObject no Count property, so a filter that
            // matches exactly one row prints nothing where the test expects 1: correct for zero rows
            // and for two, blank for the one case a well-targeted assertion is most likely to produce.
            if (block.Lines[i].Contains("Where-Object", StringComparison.Ordinal)
                && block.Lines[i].Contains(".Count", StringComparison.Ordinal)
                && !block.Lines[i].Contains("@(", StringComparison.Ordinal))
            {
                yield return $"{path}:{number}: a filtered .Count reports blank for exactly one match; "
                    + "use TestProbe json --where with --length-equals";
            }

            foreach ((string construct, string instead) in PowerShellLogic(block.Language, block.Lines[i]))
                yield return $"{path}:{number}: `{construct}` is shell logic; use {instead}";
        }
    }

    /// <summary>
    /// Fence languages that spell a loop, a <c>;</c> or a <c>|</c> as a shell does and mean their own: a page
    /// script, and the index's document template. Only what no language but PowerShell spells is reported
    /// in them.
    /// </summary>
    private static readonly HashSet<string> SharedSpellingFenceLanguages =
        [with(StringComparer.OrdinalIgnoreCase), "js", "markdown"];

    /// <summary>
    /// The PowerShell logic in one line, at most one finding of each kind, so a fence that only loses its
    /// label still reads as unconverted.
    /// </summary>
    /// <remarks>
    /// A quoted argument's text is not shell logic, so quoted text is left out. The exception is a variable:
    /// PowerShell expands one inside double quotes, so only single-quoted text is left out there.
    /// </remarks>
    /// <param name="language">The fence's label; empty where it has none.</param>
    /// <param name="line">The line to read.</param>
    /// <returns>Each construct as written, paired with the suite's own way to do the same.</returns>
    private static IEnumerable<(string Construct, string Instead)> PowerShellLogic(string language, string line)
    {
        string unquoted = QuotedText().Replace(line, "");
        string expanded = QuotedText().Replace(line, quoted => quoted.Value[0] == '\'' ? "" : quoted.Value);

        List<(Match Found, string Instead)> readings =
        [
            (PowerShellVariable().Match(expanded), "the value itself, or a file one command writes and the next reads"),
            (PowerShellCmdlet().Match(unquoted), "a TestProbe command, or scripts/testing/http.csx for a request"),
            (PowerShellTypeLiteral().Match(unquoted), "a TestProbe option"),
            (PowerShellContinuation().Match(unquoted), "the whole command on one line"),
        ];

        if (!SharedSpellingFenceLanguages.Contains(language))
        {
            readings.Add((ScriptBlock().Match(unquoted), "one command per line, or http.csx --wait-for or TestProbe wait-field to wait"));
            readings.Add((CommandSeparator().Match(unquoted), "one command per line, passing data through a file"));
        }

        foreach ((Match found, string instead) in readings)
        {
            if (found.Success)
                yield return (found.Groups["construct"].Value, instead);
        }
    }

    #endregion

    #region Scanning

    /// <summary>
    /// Where each fenced code block opens and closes, by the CommonMark rule.
    /// </summary>
    /// <remarks>
    /// Any fence line opens a block, and only a bare fence at least as long as the opening one closes
    /// it, since a closing fence cannot carry an info string (CommonMark 0.31.2, fenced code blocks,
    /// example 147). This suite needs exactly that rule and neither of its approximations: a boolean
    /// toggle reads the nested fence in the index's own template sample as a close, and depth counting
    /// reads the bare fence a document uses to quote program output as one. Both shapes are present
    /// here, which is how one file came to hold a scanner of each kind, each correct only for the input
    /// its own caller happened to pass. See #339 step 13.
    /// </remarks>
    /// <param name="lines">The document's lines.</param>
    /// <returns>
    /// One entry per block: the 0-based line of its opening fence, of its closing fence or -1 where it
    /// is never closed, and the opening fence's info string.
    /// </returns>
    private static List<(int Open, int Close, string Language)> FenceSpans(IReadOnlyList<string> lines)
    {
        List<(int Open, int Close, string Language)> spans = [];

        int open = -1;
        int length = 0;
        string language = "";

        for (int i = 0; i < lines.Count; i++)
        {
            int backticks = LeadingBackticks(lines[i]);

            if (backticks == 0)
                continue;

            string info = lines[i][backticks..].Trim();

            if (open < 0)
            {
                open = i;
                length = backticks;
                language = info;
                continue;
            }

            if (backticks >= length && info.Length == 0)
            {
                spans.Add((open, i, language));
                open = -1;
            }
        }

        if (open >= 0)
            spans.Add((open, -1, language));

        return spans;
    }

    /// <summary>
    /// True when the text holds the phrase, ignoring case, with no letter or digit directly before or
    /// after it.
    /// </summary>
    /// <param name="text">The text to search.</param>
    /// <param name="phrase">The phrase to find.</param>
    /// <returns>True on a whole-word match.</returns>
    private static bool ContainsWholeWords(string text, string phrase)
    {
        int start = 0;

        while ((start = text.IndexOf(phrase, start, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = start + phrase.Length;
            bool openBoundary = start == 0 || !char.IsLetterOrDigit(text[start - 1]);
            bool closeBoundary = end == text.Length || !char.IsLetterOrDigit(text[end]);

            if (openBoundary && closeBoundary)
                return true;

            start++;
        }

        return false;
    }

    /// <summary>The length of a line's opening run of backticks, or 0 where it is not a fence.</summary>
    /// <param name="line">The line to measure.</param>
    /// <returns>Three or more, or 0.</returns>
    private static int LeadingBackticks(string line)
    {
        int count = 0;

        while (count < line.Length && line[count] == '`')
            count++;

        return count >= 3 ? count : 0;
    }

    /// <summary>True when a document carries one template element.</summary>
    /// <param name="documentText">The document's text.</param>
    /// <param name="headings">Its section headings, already read.</param>
    /// <param name="element">The element to look for.</param>
    /// <returns>True when the element is present.</returns>
    private static bool Carries(string documentText, List<string> headings, TemplateElement element) =>
        element.IsSection
            ? headings.Contains(element.Text)
            : Lines(documentText).Any(l => l.TrimStart().StartsWith(element.Text, StringComparison.Ordinal));

    #endregion

    #region Patterns

    /// <summary>One quoted argument, in either quote, read left to right so one kind can hold the other.</summary>
    [GeneratedRegex("""
        "[^"]*"|'[^']*'
        """)]
    private static partial Regex QuotedText();

    /// <summary>A variable, with or without a scope, or a subexpression.</summary>
    [GeneratedRegex(@"(?<construct>\$\(|\$(?:\w+:)?[A-Za-z_]\w*)")]
    private static partial Regex PowerShellVariable();

    /// <summary>
    /// A cmdlet where a command can begin, by the verbs PowerShell uses. The position and the verb keep
    /// <c>test-env.csx</c> and a value such as <c>new-item</c> out, and the colon a header's name.
    /// </summary>
    [GeneratedRegex(
        @"(?:^|[|;({&])\s*(?<construct>(?:Add|Clear|Compare|Convert|ConvertFrom|ConvertTo|Copy|Expand|Export|ForEach"
        + @"|Format|Get|Group|Import|Invoke|Join|Measure|Move|New|Out|Push|Pop|Read|Remove|Rename|Resolve|Select"
        + @"|Set|Sort|Split|Start|Stop|Tee|Test|Wait|Where|Write)-[A-Za-z]{3,}\b)(?!\s*:)",
        RegexOptions.IgnoreCase)]
    private static partial Regex PowerShellCmdlet();

    /// <summary>A .NET type used as a value, such as <c>[regex]::</c>.</summary>
    [GeneratedRegex(@"(?<construct>\[[\w.]+\]::)")]
    private static partial Regex PowerShellTypeLiteral();

    /// <summary>A backtick that carries a command over to the next line.</summary>
    [GeneratedRegex(@"\s(?<construct>`)\s*$")]
    private static partial Regex PowerShellContinuation();

    /// <summary>A loop, a condition or another script block, where a command can begin.</summary>
    [GeneratedRegex(
        @"(?:^|[|;}])\s*(?<construct>(?:(?:if|elseif|else|while|until|for|foreach|switch|do|try|catch|finally"
        + @"|function\s+[\w-]+)\s*|&\s*(?=\{))[({])",
        RegexOptions.IgnoreCase)]
    private static partial Regex ScriptBlock();

    /// <summary>
    /// A pipe, a command separator or a redirect. A placeholder such as <c>&lt;name&gt;</c> is not a
    /// redirect, so one counts only after whitespace.
    /// </summary>
    [GeneratedRegex(@"(?<construct>\|\|?|&&|;|(?<=\s)\d?>>?(?![=>]))")]
    private static partial Regex CommandSeparator();

    /// <summary>A document's <c># </c> title line.</summary>
    [GeneratedRegex(@"^#\s+[^#\s].*$", RegexOptions.Multiline)]
    private static partial Regex DocumentTitle();

    /// <summary>
    /// A level-two heading. The <c>[^#]</c> keeps it from matching a <c>### </c> step heading.
    /// </summary>
    [GeneratedRegex(@"^##\s+(?<name>[^#].*?)\s*$")]
    private static partial Regex SectionHeading();

    /// <summary>A template header field, such as <c>**Smoke:**</c>.</summary>
    [GeneratedRegex(@"^\*\*(?<name>[^*:]+):\*\*")]
    private static partial Regex TemplateHeaderField();

    /// <summary>A markdown link's target.</summary>
    [GeneratedRegex(@"\]\((?<target>[^)]+)\)")]
    internal static partial Regex MarkdownLinkTarget();

    /// <summary>The one spelling a measured effect opens with.</summary>
    [GeneratedRegex(@"\*\*Measured\s+\d{4}-\d{2}-\d{2}")]
    private static partial Regex MeasurementMarker();

    /// <summary>
    /// A document's Observed effect section, up to the next top-level heading or the end of the
    /// document, so a document that ends on this section is still read.
    /// </summary>
    [GeneratedRegex(
        @"^## Observed effect\s*$(?<body>.*?)(?=^## |\z)",
        RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex ObservedEffectSection();

    /// <summary>A document's Determinism section, up to the next top-level heading or the end.</summary>
    [GeneratedRegex(
        @"^## Determinism\s*$(?<body>.*?)(?=^## |\z)",
        RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex DeterminismSection();

    /// <summary>A document's <c>Deterministic:</c> field and its answer.</summary>
    [GeneratedRegex(
        @"^\*\*Deterministic:\*\*\s*(?<answer>yes|no)\s*$",
        RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex DeterminismDeclaration();

    /// <summary>A numbered step heading, such as <c>### 3. Reset the database</c>.</summary>
    [GeneratedRegex(@"^###\s+(?<number>\d+)\.\s")]
    private static partial Regex StepHeading();

    /// <summary>A paragraph whose text can excuse a failing step: <c>**Expected…</c> or <c>**On failure…</c>.</summary>
    [GeneratedRegex(@"^\*\*(Expected|On failure)\b")]
    private static partial Regex ExcusableLabel();

    /// <summary>Any bold label opening a paragraph, which ends the paragraph before it.</summary>
    [GeneratedRegex(@"^\*\*[^*]+:\*\*")]
    private static partial Regex ParagraphLabel();

    /// <summary>
    /// The awaiting-measurement section, from its own heading up to the next top-level heading.
    /// </summary>
    [GeneratedRegex(
        @"^## Observed effects awaiting measurement$.*?(?=^## )",
        RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex AwaitingMeasurementSection();

    #endregion
}
