using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace Shared.IntroVideo.Editor
{
    /// <summary>How an intro video sits in its scene.</summary>
    [Serializable]
    public struct IntroVideoLayout
    {
        /// <summary>The root object's name; a root of that name built before is replaced.</summary>
        public string Name;

        /// <summary>The canvas's sorting order: over every other canvas of the first screen.</summary>
        public int SortingOrder;

        /// <summary>The backdrop's colour, the video's edges' colour, so the picture runs into it.</summary>
        public Color Background;

        /// <summary>The picture's width over its height when there is no clip to read it from.</summary>
        public float Aspect;

        public static IntroVideoLayout Default => new()
        {
            Name = "IntroVideo",
            SortingOrder = 5000,
            Background = Color.black,
            Aspect = 9f / 16f,
        };
    }

    /// <summary>
    /// Builds an <see cref="IntroVideo"/> into a scene, replacing one built before: a canvas over everything, filled
    /// with the backdrop's colour so it hides what is under it and takes its taps, and the video on it as large as the
    /// screen holds it whole, its sound through an AudioSource of its own.
    /// </summary>
    public static class IntroVideoBuilder
    {
        private const string UndoName = "Build Intro Video";

        /// <summary>
        /// Opens the scene if it isn't, builds the intro into it with <see cref="Build{T}"/>, lets
        /// <paramref name="wire"/> hook it to the game's objects, and saves the scene. False (and nothing saved) when
        /// the clip is missing.
        /// </summary>
        public static bool BuildInto<T>(string scenePath, VideoClip clip, IntroVideoLayout layout, Action<T> wire = null)
            where T : IntroVideo
        {
            if (clip == null)
            {
                Debug.LogError($"[IntroVideoBuilder] No clip for the intro in {scenePath}.");
                return false;
            }

            var scene = SceneManager.GetSceneByPath(scenePath);
            var openedHere = !scene.isLoaded;
            if (openedHere)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            }

            try
            {
                var intro = Build<T>(scene, clip, layout);
                wire?.Invoke(intro);
                EditorSceneManager.MarkSceneDirty(scene);
                return EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (openedHere)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        /// <summary>Builds the intro into an open scene and returns it; the clip may be null, the picture then <see cref="IntroVideoLayout.Aspect"/>.</summary>
        public static T Build<T>(Scene scene, VideoClip clip, IntroVideoLayout layout) where T : IntroVideo
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == layout.Name)
                {
                    Undo.DestroyObjectImmediate(root);
                }
            }

            var intro = new GameObject(layout.Name) { layer = LayerMask.NameToLayer("UI") };
            Undo.RegisterCreatedObjectUndo(intro, UndoName);
            SceneManager.MoveGameObjectToScene(intro, scene);
            var canvas = intro.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = layout.SortingOrder;
            intro.AddComponent<GraphicRaycaster>();

            var backdrop = Stretched("Backdrop", intro.transform).AddComponent<Image>();
            backdrop.color = layout.Background;

            var screenObject = Stretched("Screen", intro.transform);
            var screen = screenObject.AddComponent<RawImage>();
            screen.raycastTarget = false;
            screen.enabled = false;
            var fitter = screenObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = clip != null && clip.height > 0 ? (float)clip.width / clip.height : layout.Aspect;

            var sound = intro.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            var player = intro.AddComponent<VideoPlayer>();
            player.clip = clip;
            player.playOnAwake = false;
            player.isLooping = false;
            player.waitForFirstFrame = true;
            player.skipOnDrop = true;
            player.renderMode = VideoRenderMode.APIOnly;
            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.controlledAudioTrackCount = 1;
            player.EnableAudioTrack(0, true);
            player.SetTargetAudioSource(0, sound);

            var view = intro.AddComponent<T>();
            var fields = new SerializedObject(view);
            fields.FindProperty("player").objectReferenceValue = player;
            fields.FindProperty("sound").objectReferenceValue = sound;
            fields.FindProperty("screen").objectReferenceValue = screen;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static GameObject Stretched(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return child;
        }
    }
}
