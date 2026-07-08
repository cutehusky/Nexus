using System.Collections.Generic;
using System.Threading.Tasks;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// Unified storage for agent run context.
///
/// <para>Replaces the previous split between <see cref="IConversation"/> and
/// <see cref="IStateStorage"/> by treating each run as a first-class entity
/// with its own messages, state snapshot, and checkpoint data.</para>
///
/// <para><b>Context Restoration Logic:</b></para>
/// <list type="bullet">
///   <item><description>
///     If <c>runId</c> exists and the run is <b>not finished</b> → resume:
///     restore from checkpoint, load aggregated messages from parent chain.
///   </description></item>
///   <item><description>
///     If <c>runId</c> does <b>not</b> exist and <c>parentRunId</c> is provided → new branch:
///     load parent state, create new run with parent pointer.
///   </description></item>
///   <item><description>
///     If <c>runId</c> does <b>not</b> exist and no parent → new root run:
///     create fresh run record.
///   </description></item>
/// </list>
/// </summary>
public interface IRunStore
{
    /// <summary>
    /// Gets a run record by its unique run ID within the given thread, or null if none exists.
    /// </summary>
    Task<RunRecord?> GetRunAsync(string threadId, string runId);

    /// <summary>
    /// Saves (creates or updates) a run record.
    /// The <see cref="RunRecord.ThreadId"/> must be set correctly.
    /// </summary>
    Task SaveRunAsync(RunRecord run);

    /// <summary>
    /// Aggregates all messages from this run and its parent chain
    /// (walking up via <see cref="RunRecord.ParentRunId"/>).
    /// Parent messages come before child messages in chronological order.
    /// </summary>
    Task<IReadOnlyList<IMessage>> GetAggregatedMessagesAsync(string threadId, string runId);
}
