using System;
using System.Collections.Generic;
using Scavenger.Audio;
using Scavenger.UI;
using UnityEngine;

namespace Scavenger.Story
{
    public class StoryCharSnapshot
    {
        public string actorId = string.Empty;
        public string spritePath;
        public string expression = CharacterExpressionIds.Default;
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
        public readonly Dictionary<string, StoryCharSnapshot> characters = new Dictionary<string, StoryCharSnapshot>(StringComparer.OrdinalIgnoreCase);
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
                        {
                            string actorId = action.ResolveActorId();
                            if (!string.IsNullOrEmpty(actorId))
                            {
                                snapshot.characters[actorId] = new StoryCharSnapshot
                                {
                                    actorId = actorId,
                                    spritePath = action.spritePath,
                                    expression = CharacterExpressionIds.Normalize(action.expression),
                                    slot = action.slot,
                                    offsetX = action.offsetX,
                                    offsetY = action.offsetY,
                                    scale = action.scale > 0.01f ? action.scale : 1f,
                                    flipX = action.flipX,
                                    emoteType = applyEmotes ? action.emoteType : StoryEmoteType.None
                                };
                            }
                            break;
                        }

                        case StoryActionType.CharMove:
                        {
                            string actorId = action.ResolveActorId();
                            if (!string.IsNullOrEmpty(actorId) && snapshot.characters.TryGetValue(actorId, out var moved))
                            {
                                moved.slot = action.slot;
                                moved.offsetX = action.offsetX;
                                moved.offsetY = action.offsetY;
                            }
                            break;
                        }

                        case StoryActionType.CharHide:
                        {
                            string actorId = action.ResolveActorId();
                            if (string.IsNullOrEmpty(actorId))
                            {
                                snapshot.characters.Clear();
                            }
                            else
                            {
                                snapshot.characters.Remove(actorId);
                            }
                            break;
                        }

                        case StoryActionType.CharAnim:
                        {
                            string actorId = action.ResolveActorId();
                            if (!string.IsNullOrEmpty(actorId) && snapshot.characters.TryGetValue(actorId, out var animated))
                            {
                                if (!string.IsNullOrWhiteSpace(action.expression))
                                {
                                    animated.expression = CharacterExpressionIds.Normalize(action.expression);
                                }
                                if (applyEmotes && action.emoteType != StoryEmoteType.None)
                                {
                                    animated.emoteType = action.emoteType;
                                }
                            }
                            break;
                        }

                        case StoryActionType.CharExpression:
                        {
                            string actorId = action.ResolveActorId();
                            if (!string.IsNullOrEmpty(actorId) && snapshot.characters.TryGetValue(actorId, out var expressed))
                            {
                                expressed.expression = CharacterExpressionIds.Normalize(action.expression);
                                if (applyEmotes && action.emoteType != StoryEmoteType.None)
                                {
                                    expressed.emoteType = action.emoteType;
                                }
                            }
                            break;
                        }
                    }
                }
            }

            return snapshot;
        }
    }
}
