using System;
using System.Linq;
using System.Reflection;
using KKStudioSocket.Services;
using Newtonsoft.Json;
using Studio;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    // Native edits can fail after a Unity setter has already changed the scene.
    internal abstract class SceneEditHandler : BaseCommandHandler
    {
        protected SceneEditHandler(Action<string> reply) : base(reply) { }
        protected bool Editing;
        protected static Studio.Studio App => Studio.Studio.Instance;
        protected static SceneInfo Scene => App.sceneInfo;

        protected void Run(Func<object> execute)
        {
            try { SendResult(execute()); }
            catch (Exception ex)
            {
                if (!Editing) { SendFailure(ex); return; }
                Send(JsonConvert.SerializeObject(new {
                    type = "error", code = (ex as CommandException)?.Code ?? "EDIT_FAILED",
                    message = ex.GetBaseException().Message, partialMutation = true
                }));
            }
        }

        protected static CommandException Invalid(string message) => new CommandException("INVALID_ARGUMENT", message);
        protected static CommandException Missing(string feature) =>
            new CommandException("CAPABILITY_UNAVAILABLE", feature + " is unavailable in this scene or Studio build.");

        internal static T Field<T>(object owner, string field) where T : UnityEngine.Object =>
            owner?.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(owner) as T;

        protected static void Range(float? value, string name, float min = 0, float max = float.MaxValue)
        {
            if (value.HasValue && (!TransformResolver.Finite(value.Value) || value < min || value > max))
                throw Invalid("Invalid " + name + " (expected a finite value in [" + min + ", " + max + "]).");
        }

        protected static float[] RGB(Color c) => new[] { c.r, c.g, c.b };

        protected static Color ColorValue(float[] value, Color current)
        {
            if (value == null) return current;
            if ((value.Length != 3 && value.Length != 4) || value.Any(x => !TransformResolver.Finite(x) || x < 0 || x > 1))
                throw Invalid("Supply RGB or RGBA in [0,1].");
            return new Color(value[0], value[1], value[2], value.Length == 4 ? value[3] : current.a);
        }

        protected static OCIChar Actor(int? id, bool edit = false)
        {
            var actor = TransformResolver.Find(id) as OCIChar;
            if (actor == null) throw new CommandException("NOT_CHARACTER", "Expected a character ID.");
            if (actor.charInfo == null || !actor.charInfo.loadEnd || actor.charFileStatus == null)
                throw new CommandException("CHARACTER_NOT_READY", "Wait for character loading to complete.");
            if (edit && AnimationControlGuard.Query(id).IsActive)
                throw new CommandException("CONTROL_CONFLICT", "Release animation control or MMDD motion before editing this character.");
            return actor;
        }
    }
}
