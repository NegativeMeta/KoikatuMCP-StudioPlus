using System;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;

namespace KKStudioSocket.Commands
{
    internal sealed class TimelineCommandHandler : SceneEditHandler
    {
        internal TimelineCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(TimelineCommand cmd) => Run(() =>
        {
            var timeline = new TimelineAdapter();
            switch (cmd.command)
            {
                case "timeline_status": break;
                case "timeline_tracks": return timeline.List();
                case "timeline_pause": timeline.Pause(); break;
                case "timeline_seek": timeline.Seek(cmd.time); break;
                case "timeline_play": timeline.Play(cmd); break;
                case "timeline_create_track":
                case "timeline_set_keyframe":
                case "timeline_set_keyframes":
                case "timeline_delete_keyframe": return timeline.Edit(cmd, () => Editing = true);
                default: throw Invalid("Unknown Timeline command.");
            }
            return timeline.Status();
        });
    }
}
