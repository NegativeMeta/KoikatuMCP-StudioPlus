using System;

namespace KKStudioSocket.Services
{
    public enum StudioOperationState
    {
        Idle,
        Saving,
        Loading,
        Clearing
    }

    /// <summary>
    /// Single coordinator for destructive or long-lasting Studio operations.
    /// Scene transitions lock the whole coordinator so that incompatible commands are rejected with STUDIO_BUSY.
    /// </summary>
    public static class StudioOperationCoordinator
    {
        private static readonly object Sync = new object();
        private static StudioOperationState _state = StudioOperationState.Idle;
        private static int _sceneRevision = 1;
        private static int _mutationRevision;

        public static int MutationRevision
        {
            get { lock (Sync) { return _mutationRevision; } }
        }

        public static void Mutated()
        {
            lock (Sync) { _mutationRevision++; }
        }

        public static StudioOperationState State
        {
            get { lock (Sync) { return _state; } }
        }

        public static bool IsBusy
        {
            get { lock (Sync) { return _state != StudioOperationState.Idle; } }
        }

        public static string StateName
        {
            get { lock (Sync) { return _state.ToString().ToUpperInvariant(); } }
        }

        public static int SceneRevision
        {
            get { lock (Sync) { return _sceneRevision; } }
        }

        public static bool TryBegin(StudioOperationState operation)
        {
            lock (Sync)
            {
                if (_state != StudioOperationState.Idle) return false;
                _state = operation;
                return true;
            }
        }

        public static void End()
        {
            lock (Sync)
            {
                _state = StudioOperationState.Idle;
            }
        }

        internal static Action SceneChanged { get; set; }

        public static int BumpSceneRevision()
        {
            SceneChanged?.Invoke();
            lock (Sync)
            {
                _mutationRevision++;
                _sceneRevision++;
                return _sceneRevision;
            }
        }
    }
}
