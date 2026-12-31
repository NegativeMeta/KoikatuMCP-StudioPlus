using System;
using System.Linq;
using KKStudioSocket.Services;
using WebSocketSharp;
using Studio;
using Manager;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Models.Responses;

namespace KKStudioSocket.Commands
{
    public class HierarchyCommandHandler : BaseCommandHandler
    {
        private readonly bool recordHistory;
        public HierarchyCommandHandler(Action<string> reply) : this(reply, true) { }
        internal HierarchyCommandHandler(Action<string> reply, bool recordHistory) : base(reply)
        {
            this.recordHistory = recordHistory;
        }

        private static Action<ObjectCtrlInfo> ParentState(ObjectCtrlInfo child)
        {
            var parent = child.treeNodeObject.parent;
            bool atRoot = parent == null;
            var pos = child.objectInfo.changeAmount.pos;
            var rot = child.objectInfo.changeAmount.rot;
            var scale = child.objectInfo.changeAmount.scale;
            return current =>
            {
                // SetParent triggers Studio.OnParentage, including OnDetach for a null parent.
                if (!atRoot && parent == null) return;
                Studio.Studio.Instance.treeNodeCtrl.SetParent(current.treeNodeObject, parent);
                if (current.treeNodeObject.parent != parent) return;
                var change = current.objectInfo.changeAmount;
                change.pos = pos;
                change.rot = rot;
                change.scale = scale;
                change.OnChange();
            };
        }

        public void Handle(HierarchyCommand cmd)
        {
            ApplyHierarchy(cmd);
        }

        private void ApplyHierarchy(HierarchyCommand cmd)
        {
            try
            {
                switch (cmd.command?.ToLower())
                {
                    case "attach":
                        HandleAttach(cmd);
                        break;
                    case "detach":
                        HandleDetach(cmd);
                        break;
                    default:
                        KKStudioSocketPlugin.Logger.LogWarning($"Unsupported hierarchy command: {cmd.command}");
                        SendErrorResponse($"Unsupported hierarchy command: {cmd.command}");
                        break;
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError($"Hierarchy command error: {ex.Message}");
                SendErrorResponse($"Hierarchy command error: {ex.Message}");
            }
        }

        private void HandleAttach(HierarchyCommand cmd)
        {
            try
            {
                // Parameter validation
                if (cmd.childId < 0)
                {
                    KKStudioSocketPlugin.Logger.LogWarning($"Invalid child ID: {cmd.childId}");
                    SendErrorResponse($"Invalid child ID: {cmd.childId}");
                    return;
                }

                if (cmd.parentId < 0)
                {
                    KKStudioSocketPlugin.Logger.LogWarning("Invalid parent ID. Use 'detach' command to remove parent.");
                    SendErrorResponse("Invalid parent ID. Use 'detach' command to remove parent.");
                    return;
                }

                // Find child object
                var childOci = Studio.Studio.Instance.dicInfo.Values
                    .FirstOrDefault(info => info.objectInfo.dicKey == cmd.childId);

                if (childOci == null)
                {
                    KKStudioSocketPlugin.Logger.LogWarning($"Child object with ID {cmd.childId} not found");
                    SendErrorResponse($"Child object with ID {cmd.childId} not found");
                    return;
                }

                // Find parent object
                var parentOci = Studio.Studio.Instance.dicInfo.Values
                    .FirstOrDefault(info => info.objectInfo.dicKey == cmd.parentId);

                if (parentOci == null)
                {
                    KKStudioSocketPlugin.Logger.LogWarning($"Parent object with ID {cmd.parentId} not found");
                    SendErrorResponse($"Parent object with ID {cmd.parentId} not found");
                    return;
                }

                // Check if parent can accept children
                // Most objects can be parents (folders, items, characters)
                // Lights have empty OnAttach implementation but method exists
                if (parentOci == null)
                {
                    KKStudioSocketPlugin.Logger.LogWarning($"Parent object {cmd.parentId} not found");
                    SendErrorResponse($"Parent object {cmd.parentId} not found");
                    return;
                }

                var before = recordHistory ? ParentState(childOci) : null;
                // Attach child to parent
                parentOci.OnAttach(parentOci.treeNodeObject, childOci);

                // Trigger change amount update for visual refresh                     
                childOci.objectInfo.changeAmount.OnChange();

                Studio.Studio.Instance.treeNodeCtrl.SetParent(childOci.treeNodeObject, parentOci.treeNodeObject);

                if (recordHistory && childOci.treeNodeObject.parent == parentOci.treeNodeObject)
                    UndoRedoManager.Instance.Push(new NativeEdit(childOci, before, ParentState(childOci)));
                KKStudioSocketPlugin.Logger.LogDebug($"Object {cmd.childId} attached to parent {cmd.parentId}");
                SendSuccessResponse($"Object {cmd.childId} attached to parent {cmd.parentId}");
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError($"Set parent error: {ex.Message}");
                SendErrorResponse($"Set parent error: {ex.Message}");
            }
        }

        private void HandleDetach(HierarchyCommand cmd)
        {
            try
            {
                // Parameter validation
                if (cmd.childId < 0)
                {
                    KKStudioSocketPlugin.Logger.LogWarning($"Invalid object ID: {cmd.childId}");
                    SendErrorResponse($"Invalid object ID: {cmd.childId}");
                    return;
                }

                // Find object
                var oci = Studio.Studio.Instance.dicInfo.Values
                    .FirstOrDefault(info => info.objectInfo.dicKey == cmd.childId);

                if (oci == null)
                {
                    KKStudioSocketPlugin.Logger.LogWarning($"Object with ID {cmd.childId} not found");
                    SendErrorResponse($"Object with ID {cmd.childId} not found");
                    return;
                }

                // Detach from parent
                if (oci.parentInfo != null)
                {
                    var before = recordHistory && oci.treeNodeObject != null ? ParentState(oci) : null;
                    KKStudioSocketPlugin.Logger.LogDebug("Starting OnDetach...");
                    oci.OnDetach();
                    KKStudioSocketPlugin.Logger.LogDebug("OnDetach completed");

                    // Update UI tree to reflect detachment
                    if (oci.treeNodeObject != null)
                    {
                        try
                        {
                            KKStudioSocketPlugin.Logger.LogDebug("Updating UI tree...");
                            var treeCtrl = Studio.Studio.Instance.treeNodeCtrl;
                            treeCtrl.SelectSingle(oci.treeNodeObject);
                            treeCtrl.RemoveNode();
                            KKStudioSocketPlugin.Logger.LogDebug("UI tree update completed");
                        }
                        catch (Exception uiEx)
                        {
                            KKStudioSocketPlugin.Logger.LogWarning($"UI update failed, but detach succeeded: {uiEx.Message}");
                            // Continue - detach operation was successful even if UI update failed
                        }
                    }

                    if (before != null && oci.treeNodeObject.parent == null)
                        UndoRedoManager.Instance.Push(new NativeEdit(oci, before, ParentState(oci)));
                    KKStudioSocketPlugin.Logger.LogDebug($"Object {cmd.childId} detached from parent");
                    SendSuccessResponse($"Object {cmd.childId} detached from parent");
                }
                else
                {
                    SendSuccessResponse($"Object {cmd.childId} already has no parent");
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError($"Detach error: {ex.Message}");
                SendErrorResponse($"Detach error: {ex.Message}");
            }
        }


        private void SendSuccessResponse(string message)
        {
            var response = new SuccessResponse { message = message };
            Send(Newtonsoft.Json.JsonConvert.SerializeObject(response));
        }

        private void SendErrorResponse(string message)
        {
            var response = new ErrorResponse(message);
            Send(Newtonsoft.Json.JsonConvert.SerializeObject(response));
        }
    }
}
