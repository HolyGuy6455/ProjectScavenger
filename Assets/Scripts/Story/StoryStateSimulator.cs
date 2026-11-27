using System.Collections.Generic;
using Scavenger.Audio;
using UnityEngine;

namespace Scavenger.Story
{
    public class StoryCharSnapshot
    {
        public int charId;
        public string spritePath;
        public StorySlot slot;
        public float offsetX;
        public float offsetY;
        public float scale = 1f;
        public bool flipX;
        public StoryEmoteType emoteType;
    }

    public class StoryStageSnapshot
    {
        public string bgPath = string.Empty;
        public Color fadeColor = Color.black;
        public float fadeAlpha;
        public SoundKey activeBgm = SoundKey.None;
        public readonly Dictionary<int, StoryCharSnapshot> characters = new Dictionary<int, StoryCharSnapshot>();
    }

    /// <summary>
    /// Deterministically folds story actions from step 0..inclusiveStepIndex
    /// so Edit Mode scrubbing and mid-script Play Mode start match runtime state.
    /// </summary>
    public static class StoryStateSimulator
    {
        public static StoryStageSnapshot BuildSnapshot(
            StoryScriptData script,
            int inclusiveStepIndex,
            bool includeLastStepEmotes = true)
        {
            var snapshot = new StoryStageSnapshot();
            if (script == null || script.steps == null || script.steps.Count == 0 || inclusiveStepIndex < 0)
            {
                return snapshot;
            }

            int lastIndex = Mathf.Min(inclusiveStepIndex, script.steps.Count - 1);
            for (int i = 0; i <= lastIndex; i++)
            {
                var step = script.steps[i];
                if (step == null || step.actions == null) continue;

                bool applyEmotes = includeLastStepEmotes && i == lastIndex;

                foreach (var action in step.actions)
                {
                    if (action == null) continue;

                    switch (action.actionType)
                    {
                        case StoryActionType.BgChange:
                            snapshot.bgPath = action.bgPath ?? string.Empty;
                            break;

                        case StoryActionType.ScreenFade:
                            snapshot.fadeColor = action.fadeColor;
                            snapshot.fadeAlpha = Mathf.Clamp01(action.targetAlpha);
                            break;

                        case StoryActionType.PlayBgm:
                            snapshot.activeBgm = action.soundKey;
                            break;

                        case StoryActionType.StopBgm:
                            snapshot.activeBgm = SoundKey.None;
                            break;

                        case StoryActionType.CharShow:
                            if (action.charId > 0)
                            {
                                snapshot.characters[action.charId] = new StoryCharSnapshot
                                {
                                    charId = action.charId,
                                    spritePath = action.spritePath,
                                    slot = action.slot,
                                    offsetX = action.offsetX,
                                    offsetY = action.offsetY,
                                    scale = action.scale > 0.01f ? action.scale : 1f,
                                    flipX = action.flipX,
                                    emoteType = applyEmotes ? action.emoteType : StoryEmoteType.None
                                };
                            }
                            break;

                        case StoryActionType.CharMove:
                            if (action.charId > 0 && snapshot.characters.TryGetValue(action.charId, out var moved))
                            {
                                moved.slot = action.slot;
                                moved.offsetX = action.offsetX;
                                moved.offsetY = action.offsetY;
                            }
                            break;

                        case StoryActionType.CharHide:
                            if (action.charId <= 0)
                            {
                                snapshot.characters.Clear();
                            }
                            else
                            {
                                snapshot.characters.Remove(action.charId);
                            }
                            break;

                        case StoryActionType.CharAnim:
                            if (action.charId > 0 && snapshot.characters.TryGetValue(action.charId, out var animated))
                            {
                                if (applyEmotes && action.emoteType != StoryEmoteType.None)
                                {
                                    animated.emoteType = action.emoteType;
                                }
                            }
                            break;
                    }
                }
            }

            return snapshot;
        }
    }
}
