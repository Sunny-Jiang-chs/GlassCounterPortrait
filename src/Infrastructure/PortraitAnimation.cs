using System;
using System.Collections.Generic;
using UnityEngine;

namespace GlassCounterPortrait
{
    internal sealed class PortraitAnimation
    {
        internal Sprite ResolveIdentity(SpriteRenderer renderer)
        {
            return ResolveIdentity(renderer, out _);
        }

        internal Sprite ResolveIdentity(SpriteRenderer renderer, out bool allowBatch)
        {
            allowBatch = true;
            if (renderer == null || renderer.sprite == null) return null;
            Sprite frame = renderer.sprite;
            var simple = renderer.GetComponent<SimpleAnimator>();
            var anchor = simple != null && simple.enabled ? FromSequence(simple.sprites, frame, out allowBatch) : null;
            if (anchor != null) return anchor;
            var coroutine = renderer.GetComponent<SimpleSpriteAnimator>();
            anchor = coroutine != null && coroutine.enabled ? FromSequence(coroutine.frames, frame, out allowBatch) : null;
            if (anchor != null) return anchor;

            // Sarrona 0.9.3 creates cropped cells on this renderer. Its own
            // playback component, atlas path and registered artwork must agree.
            const string prefix = "Animations/SarronaIdle/";
            var atlas = frame.texture;
            string path = atlas == null ? null : atlas.name;
            if (path == null || !path.StartsWith(prefix, StringComparison.Ordinal) ||
                ModLoader.Mods == null) return frame;
            string key = frame.name;
            if (string.IsNullOrEmpty(key) || path != prefix + key) return frame;
            var player = renderer.GetComponent("SarronaIdlePlayback") as Behaviour;
            if (player == null || !player.enabled || player.GetType().FullName != "SarronaTheDragon.SarronaIdlePlayback") return frame;
            foreach (LoadedMod mod in ModLoader.Mods)
                if (mod != null && mod.IsEnabled && mod.Manifest?.ID == "sarrona_the_dragon" &&
                    mod.Sprites != null && mod.Sprites.TryGetValue(key, out Sprite original) &&
                    original != null && original.name == key) return original;
            return frame;
        }

        private static Sprite FromSequence(IList<Sprite> clip, Sprite frame, out bool allowBatch)
        {
            allowBatch = true;
            if (clip == null || !clip.Contains(frame)) return null;
            Sprite anchor = null;
            for (int i = 0; i < clip.Count; i++)
            {
                var cell = clip[i];
                if (cell == null) continue;
                if (anchor == null) anchor = cell;
                // A list identifies one animation, not an owner for mixed artwork.
                if (cell.texture != frame.texture) allowBatch = false;
            }
            return anchor;
        }
    }
}
