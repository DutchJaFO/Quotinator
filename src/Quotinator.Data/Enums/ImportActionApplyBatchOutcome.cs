namespace Quotinator.Data.Enums;

/// <summary>What happened when an import batch was applied.</summary>
public enum ImportActionApplyBatchOutcome
{
    /// <summary>Every decided action was applied and the batch is marked applied; nothing was left holding it.</summary>
    Applied,

    /// <summary>Actions that hold the batch are still awaiting a decision, so nothing was applied.</summary>
    StillPending,

    /// <summary>No import batch exists with that id, so nothing was applied or changed.</summary>
    BatchNotFound,
}
