using System;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using UnityEngine;

namespace KKStudioSocket.Commands
{
    internal sealed class AudioCommandHandler : SceneEditHandler
    {
        internal AudioCommandHandler(Action<string> reply) : base(reply) { }

        internal void Handle(AudioCommand cmd) => Run(() =>
        {
            if (cmd.command == "audio_catalog")
                return new {
                    bgm = Info.Instance.dicBGMLoadInfo.Select(kv => new { id = kv.Key, kv.Value.name }).ToArray(),
                    environment = Info.Instance.dicENVLoadInfo.Select(kv => new { id = kv.Key, kv.Value.name }).ToArray(),
                    sources = App.dicObjectCtrl.Values.OfType<OCIItem>().Where(i => i.seComponent != null)
                        .Select(i => new { objectId = i.objectInfo.dicKey, i.seComponent.Volume, i.seComponent.IsLoop }).ToArray(),
                    createSupported = false
                };
            if (cmd.command == "sound_source_create")
                throw Missing("Arbitrary SoundSource creation (use existing SEComponent items from audio_catalog)");
            var se = (TransformResolver.Find(cmd.objectId) as OCIItem)?.seComponent;
            if (se == null) throw Missing("Item SEComponent");
            var source = Field<AudioSource>(se, "_audioSource");
            if (source == null) throw Missing("Active item audio source");
            if (cmd.command == "audio_play")
            {
                Editing = true;
                source.Play();
            }
            else if (cmd.command == "sound_source_set")
            {
                if (!cmd.volume.HasValue && !cmd.loop.HasValue) throw Invalid("Supply volume or loop.");
                Range(cmd.volume, "volume", 0, 1);
                Editing = true;
                if (cmd.volume.HasValue) source.volume = se.Volume = cmd.volume.Value;
                if (cmd.loop.HasValue) source.loop = se.IsLoop = cmd.loop.Value;
            }
            else throw Invalid("Unknown audio command.");
            return new { cmd.objectId, source.volume, source.loop, source.isPlaying };
        });
    }
}
