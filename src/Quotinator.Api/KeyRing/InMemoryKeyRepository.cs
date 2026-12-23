using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Quotinator.Logging;

namespace Quotinator.Api.KeyRing;

/// <summary>
/// The DataProtection key ring used when the configured key folder cannot be created or written (#454), so the pages
/// still render. New keys are kept in memory only, and are lost at the next restart.
/// </summary>
/// <remarks>
/// It starts with the keys the folder already holds, because a folder that cannot be written can often still be read,
/// and dropping those keys would invalidate every open page for nothing. If any of them cannot be read, none are used:
/// the unreadable file may be a revocation, which is why the framework's own folder store refuses a partial set too.
/// </remarks>
/// <param name="folder">The configured key folder, read once, here. It need not exist.</param>
/// <param name="logger">Logger a failure to read the existing keys is written to.</param>
internal sealed class InMemoryKeyRepository(DirectoryInfo folder, ILogger<InMemoryKeyRepository> logger) : IXmlRepository
{
    #region Public

    /// <summary>Whether a key exists only in memory, so a restart would lose it.</summary>
    public bool HasUnsavedKeys
    {
        get
        {
            lock (_elements)
                return _hasUnsavedKeys;
        }
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        // Copies, here and in StoreElement: XElement is mutable, and the caller owns what it is given.
        lock (_elements)
            return [.. _elements.Select(element => new XElement(element))];
    }

    /// <inheritdoc/>
    public void StoreElement(XElement element, string friendlyName)
    {
        XElement copy = new(element);
        lock (_elements)
        {
            _elements.Add(copy);
            _hasUnsavedKeys = true;
        }
    }

    #endregion

    #region Private

    private static List<XElement> ReadExistingKeys(DirectoryInfo folder, ILogger logger)
    {
        // Also false when the path is a file, which is one of the ways the folder cannot be created.
        if (!folder.Exists)
            return [];

        try
        {
            return [.. folder.EnumerateFiles("*.xml").Select(file => XElement.Load(file.FullName))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            logger.LogExceptionHandled(ex, "the existing DataProtection keys could not all be read, so none are used");
            return [];
        }
    }

    private readonly List<XElement> _elements = ReadExistingKeys(folder, logger);
    private bool _hasUnsavedKeys;

    #endregion
}
