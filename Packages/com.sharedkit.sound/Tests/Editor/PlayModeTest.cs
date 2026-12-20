using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shared.Sound.Tests
{
    /// <summary>
    /// Runs each test in Play Mode, where sources play, without reloading the domain: quicker, and the harder case,
    /// as statics and a game's static player outlive it.
    /// </summary>
    public abstract class PlayModeTest
    {
        protected const int Rate = 8000;

        private readonly List<Object> made = new();
        private bool optionsEnabled;
        private EnterPlayModeOptions options;

        [UnitySetUp]
        public IEnumerator EnterPlayMode()
        {
            optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            yield return new EnterPlayMode(false);
            if (Object.FindAnyObjectByType<AudioListener>() == null)
            {
                Make(new GameObject("Listener")).AddComponent<AudioListener>();
            }

            SetUp();
        }

        [UnityTearDown]
        public IEnumerator ExitPlayMode()
        {
            TearDown();
            Time.timeScale = 1f;
            AudioListener.pause = false;
            foreach (var item in made)
            {
                Object.DestroyImmediate(item);
            }

            made.Clear();
            yield return new ExitPlayMode();
            EditorSettings.enterPlayModeOptions = options;
            EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
        }

        protected virtual void SetUp()
        {
        }

        protected virtual void TearDown()
        {
        }

        /// <summary>When a wait that starts now has taken too long.</summary>
        protected static float Soon()
        {
            return Time.realtimeSinceStartup + 10f;
        }

        /// <summary>A wait's condition, failing the test once it has taken too long.</summary>
        protected static bool Still(bool waiting, float soon)
        {
            Assert.IsTrue(!waiting || Time.realtimeSinceStartup < soon, "timed out");
            return waiting;
        }

        protected T Make<T>(T item) where T : Object
        {
            made.Add(item);
            return item;
        }

        protected AudioClip Clip(float seconds = 5f)
        {
            var data = new float[(int)(seconds * Rate)];
            for (var i = 0; i < data.Length; i++)
            {
                data[i] = 0.1f * Mathf.Sin(2f * Mathf.PI * 200f * i / Rate);
            }

            var clip = Make(AudioClip.Create("clip", data.Length, 1, Rate, false));
            clip.SetData(data, 0);
            return clip;
        }
    }
}
