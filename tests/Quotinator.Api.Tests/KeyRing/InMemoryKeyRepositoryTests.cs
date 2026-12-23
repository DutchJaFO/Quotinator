using System.Xml.Linq;
using Quotinator.Api.KeyRing;
using Quotinator.Data.Testing.Database;
using Quotinator.Data.Testing.Fakes;

namespace Quotinator.Api.Tests.KeyRing;

/// <summary>
/// #454: the key ring used when the configured folder cannot be created or written. It keeps new keys in memory and
/// starts with the ones the folder already holds, so keys that work are not thrown away.
/// </summary>
[TestClass]
public class InMemoryKeyRepositoryTests
{
    private readonly TempDirectory _directory = new("quotinator_454_keys_");
    private readonly CapturingLogger<InMemoryKeyRepository> _logger = new();

    [TestCleanup]
    public void RemoveTheDirectory() => _directory.Dispose();

    [TestMethod]
    public void GetAllElements_ExistingKeysReadable_ReturnsThem()
    {
        WriteKey("key-one");
        WriteKey("key-two");

        InMemoryKeyRepository repository = RepositoryOver(_directory.Path);

        Assert.AreEqual("key-one, key-two", IdsIn(repository));
        Assert.IsEmpty(_logger.Messages, "nothing went wrong, so nothing is logged");
    }

    /// <summary>
    /// The file that cannot be read may be a revocation, so the keys beside it cannot be trusted either: the
    /// framework's own folder store refuses a partial set for the same reason.
    /// </summary>
    /// <param name="locked">Whether the file is held by another handle, rather than holding something that is not XML.</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetAllElements_OneExistingKeyUnreadable_ReturnsNone(bool locked)
    {
        WriteKey("key-one");
        string unreadable = Path.Combine(_directory.Path, "revocation-one.xml");
        File.WriteAllText(unreadable, "not a key");
        using FileStream? held = locked ? new(unreadable, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;

        InMemoryKeyRepository repository = RepositoryOver(_directory.Path);

        Assert.IsEmpty(repository.GetAllElements());
        Assert.ContainsSingle(_logger.Messages, "the read failure must be logged once, with its exception");
    }

    /// <summary>A key folder that does not exist, and a path that is a file, both hold no keys and are not failures.</summary>
    /// <param name="occupiedByAFile">Whether a file stands where the folder belongs.</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetAllElements_FolderMissing_ReturnsNone(bool occupiedByAFile)
    {
        string folder = Path.Combine(_directory.Path, "keys");
        if (occupiedByAFile)
            File.WriteAllText(folder, "not a directory");

        InMemoryKeyRepository repository = RepositoryOver(folder);

        Assert.IsEmpty(repository.GetAllElements());
        Assert.IsEmpty(_logger.Messages, "a folder that is not there is the condition this class exists for, not a read failure");
    }

    [TestMethod]
    public void StoreElement_KeepsTheKeyAndReportsItUnsaved()
    {
        WriteKey("key-one");
        InMemoryKeyRepository repository = RepositoryOver(_directory.Path);
        XElement stored = new("key", new XAttribute("id", "key-new"));

        repository.StoreElement(stored, "key-new");
        stored.SetAttributeValue("id", "changed by the caller afterwards");
        foreach (XElement returned in repository.GetAllElements())
            returned.SetAttributeValue("id", "changed by a reader");

        Assert.AreEqual("key-new, key-one", IdsIn(repository));
        Assert.IsTrue(repository.HasUnsavedKeys);
        Assert.HasCount(1, Directory.GetFiles(_directory.Path), "the key must not be written to the folder");
    }

    [TestMethod]
    public void HasUnsavedKeys_OnlyExistingKeys_IsFalse()
    {
        WriteKey("key-one");

        InMemoryKeyRepository repository = RepositoryOver(_directory.Path);

        Assert.HasCount(1, repository.GetAllElements(), "precondition: the existing key was read");
        Assert.IsFalse(repository.HasUnsavedKeys, "every key is in the folder, so a restart loses nothing");
    }

    private InMemoryKeyRepository RepositoryOver(string folder) => new(new DirectoryInfo(folder), _logger);

    private void WriteKey(string id) =>
        new XElement("key", new XAttribute("id", id)).Save(Path.Combine(_directory.Path, id + ".xml"));

    /// <summary>The ids of the keys held, sorted: the order files are read in is not the repository's promise.</summary>
    private static string IdsIn(InMemoryKeyRepository repository) =>
        string.Join(", ", repository.GetAllElements().Select(element => element.Attribute("id")!.Value).Order(StringComparer.Ordinal));
}
