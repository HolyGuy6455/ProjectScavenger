using System;
using System.Collections.Generic;
using Scavenger.Audio;
using UnityEngine;

namespace Scavenger.Story
{
    public enum StoryStepType
    {
        Dialogue = 0,
        Narration = 1,
        DirectorCut = 2
    }

    public enum StoryActionType
    {
        CharShow = 0,
        CharMove = 1,
        CharHide = 2,
        CharAnim = 3,
        CharExpression = 4,
        BgChange = 10,
        ScreenFade = 20,
        ScreenEffect = 21,
        PlayBgm = 30,
        StopBgm = 31,
        PlaySfx = 32,
        Wait = 40
    }

    public enum StorySlot
    {
        Left = 0,
        MidLeft = 1,
        Center = 2,
        MidRight = 3,
        Right = 4
    }

    public enum StoryCharTransition
    {
        None = 0,
        Fade = 1,
        SlideLeft = 2,
        SlideRight = 3
    }

    public enum StoryCharAnimPreset
    {
        None = 0,
        Bounce = 1,
        Shake = 2,
        Nod = 3,
        Jump = 4,
        Tilt = 5
    }

    public enum StoryEmoteType
    {
        None = 0,
        Exclamation = 1,
        Question = 2,
        Sweat = 3,
        Anger = 4,
        Heart = 5
    }

    public enum StoryBgTransition
    {
        Instant = 0,
        CrossFade = 1
    }

    public enum StoryScreenEffectType
    {
        None = 0,
        Shake = 1,
        Flash = 2
    }

    [Serializable]
    public class StoryScriptData
    {
        public string scriptId;
        public int version = 1;
        public List<StoryStep> steps = new List<StoryStep>();
    }

    [Serializable]
    public class StoryStep
    {
        public string stepId;
        public StoryStepType stepType = StoryStepType.Dialogue;
        public int speakerCharId;
        public string speakerActorId;
        public string customSpeakerLocKey;
        public string customSpeakerFallback;
        public string locKey;
        public string fallbackText;
        public bool autoFocusSpeaker = true;
        public bool waitForAdvance;
        public List<StoryAction> actions = new List<StoryAction>();

        public string GetLocalizedText()
        {
            if (!string.IsNullOrEmpty(locKey) && LocalizationManager.HasKey(locKey))
            {
                return LocalizationManager.Get(locKey);
            }
            return fallbackText ?? string.Empty;
        }

        public string GetLocalizedCustomSpeaker()
        {
            if (!string.IsNullOrEmpty(customSpeakerLocKey) && LocalizationManager.HasKey(customSpeakerLocKey))
            {
                return LocalizationManager.Get(customSpeakerLocKey);
            }
            return customSpeakerFallback ?? string.Empty;
        }

        public string ResolveSpeakerActorId()
        {
            return !string.IsNullOrWhiteSpace(speakerActorId)
                ? speakerActorId.Trim()
                : Scavenger.UI.CharacterExpressionDatabase.ToPlayableProfileId(speakerCharId);
        }
    }

    [Serializable]
    public class StoryAction
    {
        public StoryActionType actionType;
        public bool waitForCompletion;
        public float duration = 0.35f;

        // Character parameters
        public int charId;
        public string actorId;
        public string spritePath;
        public string expression;

        public string ResolveActorId()
        {
            return !string.IsNullOrWhiteSpace(actorId)
                ? actorId.Trim()
                : Scavenger.UI.CharacterExpressionDatabase.ToPlayableProfileId(charId);
        }
        public StorySlot slot = StorySlot.Center;
        public float offsetX;
        public float offsetY;
        public float scale = 1f;
        public bool flipX;
        public StoryCharTransition charTransition = StoryCharTransition.Fade;
        public StoryCharAnimPreset animPreset;
        public StoryEmoteType emoteType;

        // Background & screen parameters
        public string bgPath;
        public StoryBgTransition bgTransition = StoryBgTransition.CrossFade;
        public Color fadeColor = Color.black;
        public float targetAlpha;
        public StoryScreenEffectType screenEffect;
        public float intensity = 1f;

        // Audio parameters
        public SoundKey soundKey = SoundKey.None;
    }
}
