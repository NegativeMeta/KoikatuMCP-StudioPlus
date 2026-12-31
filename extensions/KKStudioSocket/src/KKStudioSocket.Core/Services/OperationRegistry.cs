using System;
using System.Collections.Generic;
using System.Diagnostics;
using KKStudioSocket.Commands;

namespace KKStudioSocket.Services
{
    // Accessed only from the Unity thread. One outer operation owns the dispatcher,
    // including gaps between callbacks where the native coordinator may be idle.
    internal sealed class OperationRegistry
    {
        private static readonly Queue<OperationRegistry> Recent = new Queue<OperationRegistry>();
        internal static OperationRegistry Current { get; private set; }
        internal static bool Busy => Current != null || StudioOperationCoordinator.IsBusy ||
            (Studio.Map.Instance != null && Studio.Map.Instance.isLoading);

        internal readonly string Id = Guid.NewGuid().ToString("N");
        internal readonly string Name;
        internal bool CancelRequested { get; private set; }
        internal object Progress;
        private bool Cancellable => Current == this && (Name == "batch" || Name == "video_export" || Name == "render_sequence");
        private readonly Stopwatch _timer = Stopwatch.StartNew();
        private string _status = "running";
        private string _code;

        internal OperationRegistry(string name)
        {
            Name = name;
            Current = this;
            Recent.Enqueue(this);
            if (Recent.Count > 64) Recent.Dequeue();
        }

        internal void Complete(bool success, string code)
        {
            _timer.Stop();
            _code = code;
            _status = success ? "completed" : code == "CANCELLED" ? "cancelled" : "failed";
            if (Current == this) Current = null;
        }

        internal object Report() => new
        {
            operationId = Id, name = Name, status = _status, code = _code, elapsedMs = _timer.ElapsedMilliseconds,
            cancelRequested = CancelRequested, cancellable = Cancellable, progress = Progress
        };

        internal static object Lookup(string id, bool cancel)
        {
            foreach (var operation in Recent)
            {
                if (operation.Id != id) continue;
                if (cancel)
                {
                    if (!operation.Cancellable)
                        throw new CommandException("NOT_CANCELLABLE", "Only running batches, video exports and PNG sequences can be cancelled.");
                    operation.CancelRequested = true;
                }
                return operation.Report();
            }
            throw new CommandException("OPERATION_NOT_FOUND", "Unknown or expired operation ID.");
        }
    }
}
