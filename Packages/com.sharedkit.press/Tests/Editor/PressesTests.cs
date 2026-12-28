using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Shared.Press.Tests
{
    public class PressesTests
    {
        private readonly List<Object> made = new();
        private readonly List<PressSource> reports = new();
        private readonly List<(VisualElement Control, PressSource Source)> locked = new();
        private readonly PressFeel feel = new();
        private readonly PressFeel off = new() { Depth = 1f, Wide = 0f, In = 0.04f, Out = 0.1f, Sink = 0f };
        private bool optionsEnabled;
        private EnterPlayModeOptions options;
        private VisualElement root;
        private Presses presses;
        private double now;
        private int clicks;

        [UnitySetUp]
        public IEnumerator ShowAPanel()
        {
            optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            yield return new EnterPlayMode(false);
            var settings = Make(ScriptableObject.CreateInstance<PanelSettings>());
            settings.themeStyleSheet = Make(ScriptableObject.CreateInstance<ThemeStyleSheet>());
            var document = Make(new GameObject("Document")).AddComponent<UIDocument>();
            document.panelSettings = settings;
            root = document.rootVisualElement;
            now = 100;
            clicks = 0;
            reports.Clear();
            locked.Clear();
            WatchPresses(off);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Leave()
        {
            presses.Dispose();
            foreach (var item in made)
            {
                Object.DestroyImmediate(item);
            }

            made.Clear();
            yield return new ExitPlayMode();
            EditorSettings.enterPlayModeOptions = options;
            EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
        }

        [UnityTest]
        public IEnumerator APress_GoesInByPoints_KeepsItsVolume_AndComesBackWithoutBouncing()
        {
            var button = Add();
            var below = Add();
            yield return null;
            var place = below.worldBound;

            Down(button);
            After(0.08);
            Assert.AreEqual(36f, 40f * Scale(button).y, 0.01f, "four points lower");
            Assert.AreEqual(105f, 100f * Scale(button).x, 0.01f, "wider on both sides");
            Assert.IsTrue(button.ClassListContains(Presses.PressedClass));
            After(1);
            Assert.AreEqual(40f - 4f * 1.15f, 40f * Scale(button).y, 0.01f, "sinks a little more while held");
            yield return null;
            Assert.AreEqual(place, below.worldBound, "nothing around it moves");

            Up(button);
            var last = 0f;
            for (var i = 0; i < 42; i++)
            {
                After(0.01);
                Assert.That(Scale(button).y, NUnit.Framework.Is.InRange(last, 1f));
                last = Scale(button).y;
            }

            AssertRests(button);
        }

        [UnityTest]
        public IEnumerator Moved_FollowsAControlIn_AndAlwaysEndsAtRest()
        {
            var levels = new List<float>();
            presses.Moved += (_, level) => levels.Add(level);
            var button = Add();
            yield return null;
            Down(button);
            After(0.08);
            Assert.AreEqual(1f, levels[^1], 0.001f);
            Up(button);
            After(0.01);
            After(0.5);
            Assert.AreEqual(0f, levels[^1]);
            Down(button);
            After(0.08);
            presses.LetGo();
            Assert.AreEqual(0f, levels[^1], "let go at once");
        }

        [UnityTest]
        public IEnumerator TheQuickestTap_IsSeen_AndClicksAtOnce()
        {
            var button = Add();
            yield return null;
            Down(button);
            Up(button);
            Assert.AreEqual(1, clicks, "in the same frame");
            After(0.08);
            Assert.AreEqual(0.9f, Scale(button).y, 0.001f);
            After(feel.Out);
            After(0.01);
            AssertRests(button);
        }

        [UnityTest]
        public IEnumerator ATapOnTheTopEdge_StillClicks([Values] bool padded, [Values] bool byTouch)
        {
            var button = Add();
            if (padded)
            {
                button.style.paddingTop = 9f;
                button.style.borderTopWidth = 6f;
                button.style.borderBottomWidth = 4f;
            }

            yield return null;
            var top = button.worldBound.min + new Vector2(50f, 0f);
            var expected = 0;
            foreach (var y in new[] { 0.3f, 1f, 2f, 4f, 5f, 8f })
            {
                Send(true, top + new Vector2(0f, y), byTouch);
                After(0.1);
                After(1);
                Assert.IsTrue(button.worldBound.Contains(top + new Vector2(0f, y)), $"{y}: it stays under the finger");
                Send(false, top + new Vector2(0f, y), byTouch);
                Assert.AreEqual(++expected, clicks, $"{y} points below the edge");
                After(0.01);
                After(0.5);
                AssertRests(button);
            }

            // In at the middle, and then up to the edge, with and without a frame before it lifts.
            foreach (var frame in new[] { true, false })
            {
                Send(true, top + new Vector2(0f, 20f), byTouch);
                After(0.1);
                After(1);
                Send(byTouch
                    ? PointerMoveEvent.GetPooled(new Touch { position = top + new Vector2(0f, 1f), phase = TouchPhase.Moved })
                    : PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, top + new Vector2(0f, 1f))));
                if (frame)
                {
                    After(0.01);
                }

                Send(false, top + new Vector2(0f, 1f), byTouch);
                Assert.AreEqual(++expected, clicks, $"slid to the edge, frame {frame}");
                After(0.1);
                After(0.01);
                After(0.5);
                AssertRests(button);
            }
        }

        [UnityTest]
        public IEnumerator ASlideToTheTopEdge_StillClicks_WhereverItEnds([Values] bool byPen, [Values(40f, 37.3f, 28.6f)] float height)
        {
            var button = Add();
            button.style.height = height;
            button.style.marginTop = 10.35f;
            yield return null;
            var top = button.worldBound.min + new Vector2(50f, 0f);
            var misses = new List<string>();
            for (var y = 0.15f; y < 6f; y += 0.37f)
            {
                var end = top + new Vector2(0f, y);
                Slide(byPen, TouchPhase.Began, top + new Vector2(0f, height / 2f));
                After(0.1);
                After(1);
                var edges = $"{y}: edge {button.worldBound.yMin - top.y}";
                Slide(byPen, TouchPhase.Moved, end + new Vector2(3f, 2.3f));
                edges += $", {button.worldBound.yMin - top.y}";
                After(0.01);
                edges += $", {button.worldBound.yMin - top.y}";
                Slide(byPen, TouchPhase.Moved, end);
                edges += $", {button.worldBound.yMin - top.y}";
                After(0.01);
                edges += $", {button.worldBound.yMin - top.y}, held {button.HasPointerCapture(byPen ? PointerId.penPointerIdBase : PointerId.touchPointerIdBase)}";
                Assert.LessOrEqual(button.worldBound.yMin, end.y + 0.001f, $"{y}: the edge is not below the finger");
                clicks = 0;
                Slide(byPen, TouchPhase.Ended, end);
                if (clicks != 1)
                {
                    misses.Add($"{edges}, clicks {clicks}");
                }

                After(0.1);
                After(0.01);
                After(0.5);
                AssertRests(button);
            }

            Assert.IsEmpty(misses, string.Join("; ", misses));
        }

        [UnityTest]
        public IEnumerator AfterTheExtraMove_ACancelOrARemoval_LeavesNothingPressed([Values] bool byPen, [Values] bool removes)
        {
            var button = Add();
            yield return null;
            var top = button.worldBound.min + new Vector2(50f, 0f);
            var moves = 0;
            button.RegisterCallback<PointerMoveEvent>(_ => moves++, TrickleDown.TrickleDown);
            Slide(byPen, TouchPhase.Began, top + new Vector2(0f, 20f));
            After(0.1);
            After(1);
            Slide(byPen, TouchPhase.Moved, top + new Vector2(0f, 1f));
            Assert.AreEqual(2, moves, "the finger's and the extra one");
            if (removes)
            {
                button.RemoveFromHierarchy();
            }
            else
            {
                Slide(byPen, TouchPhase.Canceled, top + new Vector2(0f, 1f));
            }

            After(0.01);
            After(0.5);
            AssertRests(button);
            Assert.IsFalse(presses.Moving);
            Slide(byPen, TouchPhase.Ended, top + new Vector2(0f, 1f));
            Assert.AreEqual(0, clicks);

            // It works as before afterwards.
            root.Add(button);
            yield return null;
            Slide(byPen, TouchPhase.Began, button.worldBound.center);
            After(0.1);
            Assert.Less(Scale(button).y, 1f);
            Slide(byPen, TouchPhase.Ended, button.worldBound.center);
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator LeavingDuringAPress_ChangesNoStyleWhileItDetaches_AndIsRightOnceBack([Values] bool wholeScreen)
        {
            var screen = new VisualElement();
            root.Add(screen);
            presses.Dispose();
            WatchPresses(off, screen);
            var levels = new List<float>();
            presses.Moved += (_, level) => levels.Add(level);
            var button = Add(screen);
            var panel = Panel(100f);
            panel.style.backgroundColor = Color.red;
            screen.Add(panel);
            yield return null;
            Down(button);
            presses.Land(panel, new LandFeel(), Growth.Up);
            After(0.05);
            Assert.Less(Scale(button).y, 1f);
            Assert.AreEqual(0f, panel.style.backgroundColor.value.a);
            var before = Look();
            var during = new List<string>();
            // After the ones of the press, and so each sees what those did.
            button.RegisterCallback<DetachFromPanelEvent>(_ => during.Add(Look()));
            panel.RegisterCallback<DetachFromPanelEvent>(_ => during.Add(Look()));
            screen.RegisterCallback<DetachFromPanelEvent>(_ => during.Add(Look()));
            if (wholeScreen)
            {
                screen.RemoveFromHierarchy();
                CollectionAssert.AreEqual(new[] { before, before, before }, during);
                Assert.AreEqual(before, Look(), "nor by the last of them");
                root.Add(screen);
            }
            else
            {
                button.RemoveFromHierarchy();
                panel.RemoveFromHierarchy();
                CollectionAssert.AreEqual(new[] { before, before }, during);
                Assert.AreEqual(before, Look(), "nor by the last of them");
                screen.Add(button);
                screen.Add(panel);
            }

            // By the package's own timer.
            yield return null;
            yield return null;
            AssertRests(button);
            Assert.AreEqual(Color.red, panel.style.backgroundColor.value);
            Assert.AreEqual(0f, levels[^1]);
            Assert.IsFalse(presses.Moving);
            clicks = 0;
            Down(button);
            After(0.08);
            Assert.AreEqual(0.9f, Scale(button).y, 0.001f, "it works as before");
            Up(button);
            Assert.AreEqual(1, clicks);

            string Look()
            {
                return $"{button.style.scale} {button.style.transformOrigin} {button.ClassListContains(Presses.PressedClass)} " +
                    $"{panel.style.backgroundColor} {panel.style.borderBottomColor} {levels.Count}";
            }
        }

        [UnityTest]
        public IEnumerator TheExtraMove_KeepsThePensSideButton()
        {
            var button = Add();
            yield return null;
            var top = button.worldBound.min + new Vector2(50f, 0f);
            var states = new List<PenStatus>();
            button.RegisterCallback<PointerMoveEvent>(evt => states.Add(evt.penStatus), TrickleDown.TrickleDown);
            Slide(true, TouchPhase.Began, top + new Vector2(0f, 20f));
            After(0.1);
            After(1);
            const PenStatus held = PenStatus.Contact | PenStatus.Barrel;
            Send(PointerMoveEvent.GetPooled(new PenData { position = top + new Vector2(0f, 1f), pressure = 1f, penStatus = held }));
            CollectionAssert.AreEqual(new[] { held, held }, states);
        }

        [UnityTest]
        public IEnumerator ASecondFingerOnTheSameButton_ClicksAsWithoutThePress_AtTheTopEdge([Values] bool firstLiftsFirst)
        {
            var plain = Add();
            plain.AddToClassList(Presses.NoneClass);
            var button = Add();
            yield return null;
            var expected = 0;
            foreach (var target in new[] { plain, button })
            {
                var top = target.worldBound.min;
                var (edge, other) = (top + new Vector2(50f, 1f), top + new Vector2(80f, 30f));
                clicks = 0;
                Fingers(0, TouchPhase.Began, top + new Vector2(50f, 20f));
                Fingers(1, TouchPhase.Began, other);
                After(0.1);
                After(1);
                Fingers(0, TouchPhase.Moved, edge);
                After(0.01);
                Fingers(firstLiftsFirst ? 0 : 1, TouchPhase.Ended, firstLiftsFirst ? edge : other);
                After(0.1);
                if (target == button)
                {
                    Assert.IsTrue(button.ClassListContains(Presses.PressedClass), "the other finger still holds it");
                }

                Fingers(firstLiftsFirst ? 1 : 0, TouchPhase.Ended, firstLiftsFirst ? other : edge);
                After(0.1);
                After(0.01);
                After(0.5);
                AssertRests(target);
                if (target == plain)
                {
                    expected = clicks;
                }
            }

            Assert.AreEqual(expected, clicks);
            Assert.IsFalse(presses.Moving);

            void Fingers(int finger, TouchPhase phase, Vector2 position)
            {
                var touch = new Touch { fingerId = finger, position = position, phase = phase };
                Send(phase switch
                {
                    TouchPhase.Began => PointerDownEvent.GetPooled(touch),
                    TouchPhase.Moved => PointerMoveEvent.GetPooled(touch),
                    _ => (EventBase)PointerUpEvent.GetPooled(touch)
                });
            }
        }

        [UnityTest]
        public IEnumerator AButtonAsWideAsItsWords_KeepsItsPlace_AndNothingIsLaidOutAgain()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.FlexStart;
            root.Add(row);
            var first = Worded("Words", row);
            var second = Worded("Next", row);
            yield return null;
            yield return null;
            var place = first.worldBound;
            var next = second.worldBound;
            Assert.Greater(place.width, 20f, "it has its words' width");
            var layouts = 0;
            first.RegisterCallback<GeometryChangedEvent>(_ => layouts++);
            second.RegisterCallback<GeometryChangedEvent>(_ => layouts++);
            for (var i = 0; i < 2; i++)
            {
                Down(first);
                After(0.1);
                Assert.IsFalse(NeedsLayout(first), "pressed");
                yield return null;
                Assert.AreEqual(next, second.worldBound, "during");
                Assert.AreEqual(place.size, first.layout.size);
                Up(first);
                After(0.01);
                After(0.5);
                Assert.IsFalse(NeedsLayout(first), "let go");
                yield return null;
                Assert.AreEqual(place, first.worldBound, "after");
                Assert.AreEqual(next, second.worldBound);
            }

            Assert.AreEqual(0, layouts);
            Assert.AreEqual(0, first.hierarchy.childCount, "nothing left on it");
            first.text = "Many more words";
            Assert.IsTrue(NeedsLayout(first), "the check itself works");
            yield return null;
            yield return null;
            Assert.Greater(first.layout.width, place.width + 20f, "it still follows its words");
            first.Clear();
            Down(first);
            After(0.1);
            Assert.Less(Scale(first).y, 1f);
            Up(first);
            After(0.01);
            After(0.5);
            AssertRests(first);
        }

        [UnityTest]
        public IEnumerator ATapThatSomethingAboveTakes_LetsGo_AndReportsNothing([Values] bool inOneFrame)
        {
            // As a moving list does: it keeps the tap that stops it from its cards.
            var list = new ScrollView();
            list.style.height = 60f;
            root.Add(list);
            var card = Add(list);
            Add(list);
            Add(list);
            list.contentViewport.RegisterCallback<PointerDownEvent>(evt =>
            {
                list.contentViewport.CapturePointer(evt.pointerId);
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            list.contentViewport.RegisterCallback<PointerUpEvent>(evt => list.contentViewport.ReleasePointer(evt.pointerId));
            yield return null;
            yield return null;
            Down(card);
            if (!inOneFrame)
            {
                After(0.1);
                After(0.5);
                AssertRests(card);
            }

            Up(card);
            After(0.1);
            After(0.01);
            After(0.5);
            AssertRests(card);
            Assert.IsEmpty(reports);
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator AFingerLiftedOverNothing_LetsGo([Values] bool off, [Values] bool moves)
        {
            var control = off ? Add() : new VisualElement();
            if (off)
            {
                control.SetEnabled(false);
            }
            else
            {
                control.AddToClassList(Presses.PressClass);
                control.style.width = 100f;
                control.style.height = 40f;
                root.Add(control);
            }

            yield return null;
            var nothing = control.worldBound.center + new Vector2(0f, 200f);
            Assert.AreNotSame(root, root.panel.Pick(nothing), "the root is not there");
            Down(control);
            After(0.1);
            Assert.Less(Scale(control).y, 1f);
            if (moves)
            {
                Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, nothing)));
                After(0.01);
                After(0.5);
                AssertRests(control);
            }

            Send(PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, nothing)));
            After(0.01);
            After(0.5);
            AssertRests(control);
            Assert.IsFalse(presses.Moving);
        }

        [UnityTest]
        public IEnumerator AGameThatRemovesOrLetsGo_WhileItHears_LeavesNothingPressed([Values] bool removes, [Values] bool atRest)
        {
            var buttons = new[] { Add(), Add(), Add() };
            yield return null;
            var fired = false;
            presses.Moved += (_, level) =>
            {
                if (fired || atRest != (level == 0f))
                {
                    return;
                }

                fired = true;
                if (removes)
                {
                    buttons[0].RemoveFromHierarchy();
                    buttons[2].RemoveFromHierarchy();
                }
                else
                {
                    presses.LetGo();
                }
            };
            foreach (var button in buttons)
            {
                Submit(button);
            }

            After(0.08);
            After(0.01);
            After(0.5);
            After(0.5);
            Assert.IsTrue(fired);
            foreach (var button in buttons)
            {
                AssertRests(button);
            }

            Assert.IsFalse(presses.Moving);
        }

        [UnityTest]
        public IEnumerator WhatTheGameSetOnAControl_Stays([Values(0, 1, 2)] int how)
        {
            var button = Add();
            button.style.scale = new Scale(new Vector2(1.5f, 1.5f));
            button.style.transformOrigin = new TransformOrigin(0f, 0f);
            yield return null;
            Down(button);
            After(0.08);
            Assert.AreEqual(1.5f * 0.9f, Scale(button).y, 0.001f, "on top of its own");
            switch (how)
            {
                case 0:
                    Up(button);
                    After(0.01);
                    After(0.5);
                    break;
                case 1:
                    presses.LetGo();
                    break;
                default:
                    presses.Dispose();
                    break;
            }

            Assert.AreEqual(new Vector2(1.5f, 1.5f), Scale(button));
            Assert.AreEqual(new TransformOrigin(0f, 0f), button.style.transformOrigin.value);
        }

        [UnityTest]
        public IEnumerator AControlBuiltAnew_GivesWayWithItsNewFace()
        {
            var button = Add();
            yield return null;
            for (var i = 0; i < 2; i++)
            {
                button.Clear();
                var face = new VisualElement();
                face.AddToClassList(Presses.FaceClass);
                face.style.height = 30f;
                button.Add(face);
                yield return null;
                Down(button);
                After(0.1);
                Assert.Less(Scale(face).y, 1f);
                Assert.AreEqual(Vector2.one, Scale(button));
                Up(button);
                After(0.01);
                After(0.5);
                AssertRests(face);
            }
        }

        [UnityTest]
        public IEnumerator RefusingOneControl_LeavesTheOther()
        {
            var first = Add();
            var second = Add();
            yield return null;
            Submit(first);
            Submit(second);
            presses.Refuse(first);
            After(0.08);
            After(0.01);
            After(0.2);
            AssertRests(first);
            Assert.Less(Scale(second).y, 1f);
            Assert.Throws<System.ArgumentNullException>(() => presses.Land(first, null, Growth.Up));
        }

        [UnityTest]
        public IEnumerator AScrollBar_DoesNotPress()
        {
            var list = new ScrollView();
            list.style.height = 60f;
            list.verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible;
            root.Add(list);
            Add(list);
            Add(list);
            yield return null;
            Down(list.verticalScroller.slider);
            After(0.1);
            Assert.IsFalse(presses.Moving);
            Assert.IsEmpty(reports);
        }

        [UnityTest]
        public IEnumerator AWholePressAndALanding_AllocateNoMoreThanWithoutThem_AfterTheFirst()
        {
            var plain = Add();
            plain.AddToClassList(Presses.NoneClass);
            var button = Add();
            var panel = Panel(200f);
            panel.style.backgroundColor = Color.red;
            yield return null;
            var land = new LandFeel();
            var downs = new Dictionary<VisualElement, Event>();
            var ups = new Dictionary<VisualElement, Event>();
            foreach (var each in new[] { plain, button })
            {
                downs[each] = Mouse(EventType.MouseDown, each.worldBound.center);
                ups[each] = Mouse(EventType.MouseUp, each.worldBound.center);
            }

            // The first ones make what is kept.
            for (var i = 0; i < 2; i++)
            {
                Whole(plain);
                Whole(button);
                Lands();
                yield return null;
            }

            reports.Clear();
            var counts = "";
            foreach (var target in new[] { plain, button })
            {
                counts += Allocations(() => Send(PointerDownEvent.GetPooled(downs[target]))) + " down, ";
                counts += Allocations(() => Run(20)) + " held, ";
                counts += Allocations(() => Send(PointerUpEvent.GetPooled(ups[target]))) + " up, ";
                counts += Allocations(() => Run(50)) + " back; ";
            }

            var none = Allocations(() => Whole(plain));
            Assert.AreEqual(none, Allocations(() => Whole(button)), $"a press; without and with it: {counts}");
            Assert.AreEqual(0, Allocations(Lands), "a landing");
            Assert.IsFalse(NeedsLayout(button));
            Assert.IsFalse(NeedsLayout(panel));
            Assert.Greater(Allocations(() => made.Add(null)) + Allocations(() => _ = new int[8]), 0, "the count itself works");
            made.RemoveAll(item => item == null);

            void Whole(VisualElement target)
            {
                Send(PointerDownEvent.GetPooled(downs[target]));
                Run(20);
                Send(PointerUpEvent.GetPooled(ups[target]));
                Run(50);
            }

            void Run(int frames)
            {
                for (var i = 0; i < frames; i++)
                {
                    After(0.01);
                }
            }

            void Lands()
            {
                presses.Land(panel, land, Growth.Up);
                for (var i = 0; i < 60; i++)
                {
                    After(0.01);
                }
            }
        }

        [UnityTest]
        public IEnumerator TheHollow_IsSeenBelowTheWords()
        {
            var screen = Screen();
            var button = Worded("WWWW", root);
            button.style.width = 160f;
            button.style.height = 60f;
            button.style.fontSize = 30f;
            button.style.color = Color.white;
            button.style.backgroundColor = new Color(0.2f, 0.25f, 0.4f);
            feel.Dent = 0f;
            yield return Frames();
            Down(button);
            After(1);
            yield return Frames();
            var without = Read(screen);
            presses.LetGo();
            Up(button);
            feel.Dent = 1f;
            Down(button);
            After(1);
            yield return Frames();
            var with = Read(screen);
            feel.Dent = 0.9f;
            int words = 0, darker = 0, lighter = 0;
            var middle = button.worldBound.center.y;
            for (var i = 0; i < with.Length; i++)
            {
                if (without[i].g > 250)
                {
                    words++;
                    Assert.Greater(with[i].g, 245, "a word is covered");
                }
                else if (without[i].g > 0 && with[i].g < without[i].g - 5)
                {
                    darker++;
                }
                else if (without[i].g > 0 && with[i].g > without[i].g + 2)
                {
                    lighter++;
                    // At the sides it begins a little above the middle, as in clay lit from above.
                    Assert.Greater(239 - i / 320, middle - 14f, "light on the upper rim would make a ring");
                }
            }

            Assert.Greater(lighter, 20, "light on the lower rim");

            Assert.Greater(words, 100, "the words are seen");
            Assert.Greater(darker, 100, "and the hollow beside them");
        }

        [UnityTest]
        public IEnumerator ALanding_IsSeenWholeFromItsFirstFrame_AndBentAtItsFarEdge([Values] bool seeThrough)
        {
            var screen = Screen();
            var panel = Panel(100f);
            var alpha = seeThrough ? 0.5f : 1f;
            panel.style.marginTop = panel.style.marginLeft = 20f;
            panel.style.backgroundColor = new Color(1f, 0f, 0f, alpha);
            panel.style.borderBottomWidth = 6f;
            panel.style.borderBottomColor = new Color(0f, 1f, 0f, alpha);
            panel.style.borderTopLeftRadius = panel.style.borderTopRightRadius = 16f;
            panel.style.borderBottomLeftRadius = panel.style.borderBottomRightRadius = 16f;
            yield return Frames();
            var rest = Read(screen);
            presses.Land(panel, new LandFeel(), Growth.Up);
            yield return Frames();
            var first = Read(screen);
            var middle = new Vector2Int(138, 60);
            var face = At(rest, middle);
            Assert.Greater(face.r, 100);
            Assert.AreEqual(face.r, At(first, middle).r, 3, "the first frame has its colour");
            Assert.AreEqual(face.g, At(first, middle).g, 3, "and nothing shines through");
            var lip = At(rest, new Vector2Int(138, 117));
            Assert.Greater(lip.g, 100);
            Assert.AreEqual(lip.g, At(first, new Vector2Int(138, 117)).g, 3, "the lower edge too");
            Assert.AreEqual(lip.r, At(first, new Vector2Int(138, 117)).r, 3, "as at rest");
            Assert.AreEqual(0, At(first, new Vector2Int(138, 18)).r, "nothing above it yet");

            After(0.09);
            yield return Frames();
            var bent = Read(screen);
            Assert.Greater(At(bent, new Vector2Int(138, 17)).r, 100, "its far edge runs on in the middle");
            Assert.AreEqual(0, At(bent, new Vector2Int(138, 14)).r, "by four points");
            Assert.AreEqual(0, At(bent, new Vector2Int(38, 17)).r, "less at its ends");
            Assert.AreEqual(0, At(bent, new Vector2Int(138, 121)).g, "the other edge stays");
            Assert.AreEqual(0, At(bent, new Vector2Int(18, 60)).r, "and its sides");

            After(1);
            yield return Frames();
            Assert.AreEqual(At(rest, middle), At(Read(screen), middle), "as before");
        }

        [UnityTest]
        public IEnumerator ALanding_HasTheCornersOfThePanel([Values(20f, 8f)] float round)
        {
            var screen = Screen();
            var panel = Panel(40f);
            panel.style.marginTop = panel.style.marginLeft = 20f;
            panel.style.backgroundColor = Color.red;
            panel.style.borderBottomWidth = 12f;
            // Its sides too, as the corners take their colour.
            panel.style.borderBottomColor = panel.style.borderLeftColor = panel.style.borderRightColor = Color.green;
            panel.style.borderTopLeftRadius = panel.style.borderTopRightRadius = round;
            panel.style.borderBottomLeftRadius = panel.style.borderBottomRightRadius = round;
            yield return Frames();
            var rest = Read(screen);
            presses.Land(panel, new LandFeel(), Growth.Up);
            yield return Frames();
            var first = Read(screen);
            // Rims are smoothed in two ways, but no point has the other colour.
            for (var y = 18; y < 62; y++)
            {
                for (var x = 18; x < 258; x++)
                {
                    var point = new Vector2Int(x, y);
                    var (was, landed) = (At(rest, point), At(first, point));
                    Assert.Less(Mathf.Max(Mathf.Abs(was.r - landed.r), Mathf.Abs(was.g - landed.g)), 160, $"{point}: {was} is {landed}");
                }
            }
        }

        [UnityTest]
        public IEnumerator ALanding_TakesTheColoursOfNow_AlsoNone()
        {
            var screen = Screen();
            var panel = Panel(100f);
            panel.style.backgroundColor = Color.red;
            yield return Frames();
            presses.Land(panel, new LandFeel(), Growth.Up);
            After(1);
            panel.style.backgroundColor = Color.clear;
            yield return Frames();
            presses.Land(panel, new LandFeel(), Growth.Up);
            yield return Frames();
            Assert.AreEqual(0, At(Read(screen), new Vector2Int(118, 50)).r, "clear before it lands");
            After(1);
            panel.style.backgroundColor = Color.red;
            presses.Land(panel, new LandFeel(), Growth.Up);
            After(0.01);
            panel.style.backgroundColor = Color.clear;
            After(0.01);
            After(1);
            Assert.AreEqual(Color.clear, panel.style.backgroundColor.value, "made clear while it lands");
        }

        [UnityTest]
        public IEnumerator ALanding_StartedAgain_GoesOnFromWhereItIs_AndKeepsAColourTheGameGivesIt()
        {
            var panel = Panel(200f);
            panel.style.backgroundColor = Color.red;
            yield return null;
            var landing = new Landing(panel);
            var top = new Vector2(118f, 0f);
            var how = new LandFeel();
            landing.Start(how, Growth.Up, 0);
            landing.Tick(0.2);
            var before = landing.Bend(top).y;
            Assert.Less(before, -1f);
            landing.Start(how, Growth.Up, 0.2);
            landing.Tick(0.2);
            Assert.AreEqual(before, landing.Bend(top).y, 0.01f);
            panel.style.backgroundColor = Color.blue;
            landing.Tick(0.25);
            Assert.AreEqual(0f, panel.style.backgroundColor.value.a);
            landing.Tick(2);
            Assert.AreEqual(Color.blue, panel.style.backgroundColor.value);
            landing.Start(how, Growth.Up, 3);
            panel.style.backgroundColor = Color.green;
            landing.Finish();
            Assert.AreEqual(Color.green, panel.style.backgroundColor.value);
            landing.Close();
        }

        [UnityTest]
        public IEnumerator SlidingOff_LetsGo_AndBackOnPressesAgain()
        {
            var button = Add();
            yield return null;
            var center = button.worldBound.center;
            Down(button);
            After(0.1);
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, center + new Vector2(0f, 300f))));
            After(0.01);
            After(0.5);
            AssertRests(button);
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, center)));
            After(0.1);
            Assert.Less(Scale(button).y, 0.91f);
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, center + new Vector2(0f, 300f))));
            Send(PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, center + new Vector2(0f, 300f))));
            After(0.1);
            After(0.5);
            AssertRests(button);
            Assert.AreEqual(0, clicks);
            Assert.AreEqual(1, reports.Count, "one press, one report");
        }

        [UnityTest]
        public IEnumerator TwoFingers_LetGoWithTheLast()
        {
            var button = Add();
            yield return null;
            Touch(button, 0, TouchPhase.Began);
            Touch(button, 1, TouchPhase.Began);
            After(0.1);
            Touch(button, 0, TouchPhase.Ended);
            After(1);
            Assert.Less(Scale(button).y, 0.91f);
            Touch(button, 1, TouchPhase.Ended);
            After(0.01);
            After(0.5);
            AssertRests(button);
            CollectionAssert.AreEqual(new[] { PressSource.Touch, PressSource.Touch }, reports);
        }

        [UnityTest]
        public IEnumerator TheKeyboard_PressesAndLetsGoByItself()
        {
            var button = Add();
            yield return null;
            Submit(button);
            Assert.AreEqual(1, clicks);
            After(0.08);
            Assert.Less(Scale(button).y, 0.91f);
            After(0.5);
            AssertRests(button);
            CollectionAssert.AreEqual(new[] { PressSource.Keys }, reports);
        }

        [UnityTest]
        public IEnumerator ADisabledButton_HardlyGivesWay_AndReportsNothing()
        {
            var button = Add();
            button.SetEnabled(false);
            yield return null;
            Down(button);
            After(0.05);
            Assert.AreEqual(39f, 40f * Scale(button).y, 0.01f, "one point");
            Up(button);
            After(0.01);
            After(0.2);
            AssertRests(button);
            Assert.AreEqual(0, clicks);
            Assert.IsEmpty(reports);
        }

        [UnityTest]
        public IEnumerator AButtonUnlockedBeforeAListTapEnds_OnlyReportsPressedWithoutLockedListeners()
        {
            var list = Panel(80f);
            list.AddToClassList(Presses.SlidesClass);
            var button = DisabledButton(list);
            yield return null;

            foreach (var listenForLocked in new[] { false, true })
            {
                presses.Dispose();
                WatchPresses(off, listenForLocked: listenForLocked);
                reports.Clear();
                button.SetEnabled(false);

                Down(button);
                After(0.04);
                Assert.IsEmpty(reports);
                button.SetEnabled(true);
                Up(button);

                var expected = listenForLocked ? System.Array.Empty<PressSource>() : new[] { PressSource.Mouse };
                CollectionAssert.AreEqual(expected, reports);
                Assert.IsEmpty(locked);
                Assert.AreEqual(0, clicks);
            }
        }

        [UnityTest]
        public IEnumerator ALockedTap_ReportsOnceOnReleaseWithoutClicking([Values("mouse", "touch", "pen")] string pointer)
        {
            if (pointer == "mouse")
            {
                presses.Dispose();
                WatchPresses(null);
            }

            var button = DisabledButton();
            var child = new VisualElement();
            child.style.flexGrow = 1f;
            button.Add(child);
            yield return null;
            var center = child.worldBound.center;
            Assert.AreSame(child, root.panel.Pick(center));
            SendTapEvent(true, center, pointer);
            After(0.1);
            Assert.IsEmpty(locked, "still holding");
            SendTapEvent(false, center, pointer);
            SendTapEvent(false, center, pointer);

            Assert.AreEqual(1, locked.Count);
            Assert.AreSame(button, locked[0].Control);
            Assert.AreEqual(pointer == "mouse" ? PressSource.Mouse : PressSource.Touch, locked[0].Source);
            Assert.AreEqual(0, clicks);
            Assert.IsEmpty(reports);
        }

        [UnityTest]
        public IEnumerator ALockedTap_DoesNotSurviveRemovingAndReturningTheControlWithoutAnimation()
        {
            presses.Dispose();
            WatchPresses(null);
            var button = DisabledButton();
            yield return null;
            var center = button.worldBound.center;

            Send(true, center, byTouch: true);
            button.RemoveFromHierarchy();
            root.Add(button);
            Assert.AreSame(button, root.panel.Pick(center), "the recycled button is already back under the finger");
            Send(false, center, byTouch: true);
            Assert.IsEmpty(locked);

            yield return null;
            Touch(button, 0, TouchPhase.Began);
            Touch(button, 0, TouchPhase.Ended);
            Assert.AreEqual(1, locked.Count, "a new tap still reports");
        }

        [UnityTest]
        public IEnumerator AReleaseOverAPopup_CannotActOnTheButtonUnderIt()
        {
            var button = DisabledButton();
            yield return null;
            var center = button.worldBound.center;
            Send(true, center, byTouch: false);
            var popup = new VisualElement();
            popup.style.position = Position.Absolute;
            popup.style.left = 0f;
            popup.style.top = 0f;
            popup.style.width = 100f;
            popup.style.height = 40f;
            root.Add(popup);
            yield return null;

            Assert.AreSame(popup, root.panel.Pick(center));
            Send(false, center, byTouch: false);

            Assert.IsEmpty(locked);
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator ALockedTap_OnlyReportsThroughTheTapDeadline([Values(0.45, 0.451)] double seconds)
        {
            var button = DisabledButton();
            yield return null;

            Down(button);
            After(seconds);
            Up(button);

            Assert.AreEqual(seconds <= 0.45 ? 1 : 0, locked.Count);
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator ALockedTap_DoesNotReportAfterSlidingBackOntoTheButton()
        {
            var button = DisabledButton();
            yield return null;
            var center = button.worldBound.center;

            Slide(false, TouchPhase.Began, center);
            Slide(false, TouchPhase.Moved, center + Vector2.right * 12f);
            Slide(false, TouchPhase.Moved, center);
            Slide(false, TouchPhase.Ended, center);

            Assert.IsEmpty(locked);
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator ALockedTap_ChecksTheActualReleasePosition()
        {
            var button = DisabledButton();
            yield return null;
            // Even within the tap's movement allowance, a lift beyond the laid-out edge isn't a tap.
            var start = new Vector2(button.worldBound.xMax - 2f, button.worldBound.center.y);
            Slide(false, TouchPhase.Began, start);
            Slide(false, TouchPhase.Ended, start + Vector2.right * 4f);
            Assert.IsEmpty(locked, "outside");

            Slide(false, TouchPhase.Began, start);
            Slide(false, TouchPhase.Ended, start - Vector2.right * 12f);
            Assert.IsEmpty(locked, "slid even without a move event");
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator ALockedTap_ASecondFingerCancelsBoth([Values] bool sameButton)
        {
            presses.Dispose();
            var pressRoot = Panel(80f);
            WatchPresses(off, pressRoot);
            var first = DisabledButton(pressRoot);
            var second = sameButton ? first : DisabledButton();
            yield return null;

            Touch(first, 0, TouchPhase.Began);
            Touch(second, 1, TouchPhase.Began);
            Touch(second, 1, TouchPhase.Ended);
            Touch(first, 0, TouchPhase.Ended);
            Assert.IsEmpty(locked);
            Assert.AreEqual(0, clicks);

            Touch(first, 0, TouchPhase.Began);
            Touch(first, 0, TouchPhase.Ended);
            Assert.AreEqual(1, locked.Count, "the next single-finger tap still reports");
        }

        [UnityTest]
        public IEnumerator ALockedTap_DoesNotReportIfUnlockedDuringTheGesture([Values] bool relock)
        {
            var button = DisabledButton();
            yield return null;

            Down(button);
            button.SetEnabled(true);
            After(0.05);
            button.SetEnabled(!relock);
            Up(button);

            Assert.IsEmpty(locked);
            Assert.AreEqual(0, clicks);
            Assert.IsEmpty(reports);
        }

        [UnityTest]
        public IEnumerator ALockedTap_DoesNotReportAfterCancellation()
        {
            var button = DisabledButton();
            yield return null;
            var center = button.worldBound.center;

            Slide(false, TouchPhase.Began, center);
            Send(PointerCancelEvent.GetPooled(new Touch { position = center, phase = TouchPhase.Canceled }));
            Slide(false, TouchPhase.Ended, center);

            Assert.IsEmpty(locked);
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator AQuickTapStoppingAScrollingList_DoesNotReportLocked()
        {
            var list = new ScrollView();
            list.style.width = 120f;
            list.style.height = 65f;
            root.Add(list);
            var button = DisabledButton(list);
            button.style.height = 140f;
            var captureOnLift = false;
            presses.Dispose();
            root.panel.visualTree.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (captureOnLift)
                {
                    list.contentContainer.CapturePointer(evt.pointerId);
                }
            }, TrickleDown.TrickleDown);
            WatchPresses(off);
            yield return null;
            yield return null;
            var center = new Vector2(button.worldBound.center.x, list.contentViewport.worldBound.center.y);
            var dragged = center - Vector2.up * 24f;

            Slide(false, TouchPhase.Began, center);
            Slide(false, TouchPhase.Moved, dragged);
            Slide(false, TouchPhase.Ended, dragged);
            Assert.Greater(list.scrollOffset.y, 0f, "the list was scrolled");
            Assert.AreSame(button, root.panel.Pick(center), "the tap is still on the button");

            Slide(false, TouchPhase.Began, center);
            Assert.AreSame(list.contentContainer, root.panel.GetCapturingElement(PointerId.touchPointerIdBase),
                "the list took the tap to stop its inertia");
            Slide(false, TouchPhase.Ended, center);
            Assert.IsEmpty(locked, "the tap stopped the scroll");

            Slide(false, TouchPhase.Began, center);
            Assert.IsNull(root.panel.GetCapturingElement(PointerId.touchPointerIdBase));
            captureOnLift = true;
            Slide(false, TouchPhase.Ended, center);
            Assert.IsEmpty(locked, "capture requested before Lift counts even before capture notifications");
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator ALockedTap_CanReachAnEnabledButtonUnderADisabledParentButNotADisabledRoot()
        {
            var parent = Panel(80f);
            var button = Add(parent);
            parent.SetEnabled(false);
            yield return null;

            Assert.IsTrue(button.enabledSelf);
            Assert.IsFalse(button.enabledInHierarchy);
            Touch(button, 0, TouchPhase.Began);
            Touch(button, 0, TouchPhase.Ended);
            Assert.AreEqual(1, locked.Count);
            Assert.AreSame(button, locked[0].Control);

            Down(button);
            root.SetEnabled(false);
            Up(button);
            Down(button);
            root.SetEnabled(true);
            Up(button);

            Assert.AreEqual(1, locked.Count, "the disabled root does not answer");
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator ARefusedPress_ComesBackQuickly()
        {
            var button = Add();
            button.clicked += presses.Refuse;
            yield return null;
            Down(button);
            After(0.1);
            Up(button);
            After(0.01);
            After(0.13);
            Assert.AreNotEqual(Vector2.one, Scale(button));
            After(0.02);
            AssertRests(button);
            Down(button);
            After(0.1);
            Assert.Less(Scale(button).y, 0.91f, "the next one is as usual");
        }

        [UnityTest]
        public IEnumerator InAList_APressIsReportedAfterARestOrATap_AndSlidingLetsGo()
        {
            var list = new ScrollView();
            list.style.height = 60f;
            root.Add(list);
            var button = Add(list);
            Add(list);
            Add(list);
            yield return null;
            yield return null;
            Assert.Greater(list.verticalScroller.highValue, 0f, "it can slide");

            var center = button.worldBound.center;
            Down(button);
            After(0.04);
            Assert.IsEmpty(reports, "not yet");
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, center - new Vector2(0f, 12f))));
            After(0.1);
            After(0.5);
            AssertRests(button);
            Assert.IsEmpty(reports, "it was sliding");
            Send(PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, center - new Vector2(0f, 12f))));

            Down(button);
            After(0.09);
            Assert.AreEqual(1, reports.Count, "rested");
            Up(button);
            Assert.AreEqual(1, reports.Count);
            Down(button);
            Up(button);
            Assert.AreEqual(2, reports.Count, "tapped");
        }

        [UnityTest]
        public IEnumerator AtTheEdgeOfAList_ItSwellsToTheFreeSide([Values(0f, 1f, 30f)] float gap, [Values] bool slides)
        {
            var list = slides ? new VisualElement() : new ScrollView();
            list.EnableInClassList(Presses.SlidesClass, slides);
            list.style.width = 200f;
            list.style.height = 60f;
            root.Add(list);
            var button = Add(list);
            button.style.marginLeft = gap;
            yield return null;
            yield return null;
            var rest = button.worldBound;
            Down(button);
            After(0.1);
            After(1);
            var now = button.worldBound;
            var left = Mathf.Min(gap, feel.Wide * (1f + feel.Sink));
            Assert.AreEqual(left, rest.xMin - now.xMin, 0.02f, "as far as the list shows");
            Assert.AreEqual(feel.Wide * (1f + feel.Sink), now.xMax - rest.xMax, 0.02f);
            Assert.AreEqual(rest.yMax, now.yMax, 0.02f);
        }

        [UnityTest]
        public IEnumerator SomethingElseTakingTheFinger_LetsGo()
        {
            var button = Add();
            yield return null;
            Down(button);
            After(0.1);
            root.CapturePointer(PointerId.mousePointerId);
            // Unity passes the finger on with its next event.
            Send(PointerMoveEvent.GetPooled(Mouse(EventType.MouseDrag, button.worldBound.center)));
            After(0.01);
            After(0.5);
            AssertRests(button);
            root.ReleasePointer(PointerId.mousePointerId);
        }

        [UnityTest]
        public IEnumerator Classes_AddLeaveOutAndPointToAFace()
        {
            var card = new VisualElement();
            card.AddToClassList(Presses.PressClass);
            card.style.height = 40f;
            root.Add(card);
            var none = Add();
            none.AddToClassList(Presses.NoneClass);
            var faced = Add();
            var face = new VisualElement();
            face.AddToClassList(Presses.FaceClass);
            face.style.flexGrow = 1f;
            faced.Add(face);
            var label = new Label("x");
            label.style.height = 40f;
            root.Add(label);
            yield return null;
            foreach (var element in new[] { card, none, faced, label })
            {
                Down(element);
                After(0.1);
                Up(element);
            }

            Down(card);
            Down(faced);
            After(0.1);
            Assert.AreEqual(Vector2.one, Scale(none));
            Assert.AreEqual(Vector2.one, Scale(label));
            Assert.AreEqual(Vector2.one, Scale(faced));
            Assert.Less(Scale(face).y, 1f);
            Assert.AreEqual(4, reports.Count, "card twice, faced twice");
        }

        [UnityTest]
        public IEnumerator Removed_LetGoOrDisposed_EverythingIsInShape()
        {
            var first = Add();
            var second = Add();
            yield return null;
            Down(first);
            After(0.1);
            first.RemoveFromHierarchy();
            After(0);
            AssertRests(first);

            Down(second);
            After(0.1);
            presses.LetGo();
            AssertRests(second);
            Assert.IsFalse(presses.Moving);

            Down(second);
            After(0.1);
            presses.Dispose();
            AssertRests(second);
            Down(second);
            After(0.1);
            AssertRests(second);
        }

        [UnityTest]
        public IEnumerator AScreenSwitchedOffUnderAFinger_LetsGo()
        {
            var button = Add();
            yield return null;
            Down(button);
            After(0.1);
            root.SetEnabled(false);
            After(0.01);
            After(0.5);
            AssertRests(button);
        }

        [UnityTest]
        public IEnumerator Landing_BendsOnlyTheEdgeItGrewTowards_ByPoints_AndComesBack(
            [Values] Growth growth, [Values(48f, 200f)] float height)
        {
            var how = new LandFeel();
            var panel = Panel(height);
            yield return null;
            var rest = panel.worldBound;
            var landing = new Landing(panel);
            landing.Start(how, growth, 0);
            landing.Tick(how.In);
            var size = panel.layout.size;
            var far = growth switch
            {
                Growth.Up => new Vector2(size.x / 2f, 0f),
                Growth.Down => new Vector2(size.x / 2f, size.y),
                Growth.Left => new Vector2(0f, size.y / 2f),
                _ => new Vector2(size.x, size.y / 2f)
            };
            var along = growth is Growth.Up or Growth.Down ? new Vector2(size.x / 2f, 0f) : new Vector2(0f, size.y / 2f);
            var run = landing.Bend(far) - far;
            Assert.AreEqual(how.Reach, run.magnitude, 0.01f);
            Assert.Greater(Vector2.Dot(run, far - size / 2f), 0f, "outwards");
            Assert.Less(Vector2.Dot(landing.Bend(far + along) - far - along, run.normalized), how.Reach * 0.3f,
                "its corners hardly");
            var near = size - far;
            Near(near, landing.Bend(near), "the edge it grew from");
            Near(near + along, landing.Bend(near + along), "and its corners");
            yield return null;
            Assert.AreEqual(rest, panel.worldBound, "nothing on it moves");

            var last = how.Reach;
            for (var i = 1; i < 42; i++)
            {
                landing.Tick(how.In + i * 0.01);
                var next = (landing.Bend(far) - far).magnitude;
                Assert.That(next, NUnit.Framework.Is.InRange(0f, last), "never past its shape");
                last = next;
            }

            landing.Tick(1);
            Assert.IsTrue(landing.Resting);
        }

        [UnityTest]
        public IEnumerator ALandingAgain_BeforeTheStylesAreThere_HasTheColoursOfTheStyleSheet([Values(0, 1, 2)] int how)
        {
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>("Packages/com.sharedkit.press/Tests/Editor/Landing.uss");
            Assert.IsNotNull(sheet);
            var screen = Screen();
            var page = new VisualElement();
            root.Add(page);
            page.styleSheets.Add(sheet);
            var panel = Panel(100f);
            page.Add(panel);
            panel.style.marginTop = panel.style.marginLeft = 20f;
            panel.style.borderBottomWidth = 6f;
            panel.AddToClassList("coloured");
            presses.Dispose();
            WatchPresses(off, page);
            yield return Frames();
            Assert.AreEqual(Color.red, panel.resolvedStyle.backgroundColor, "by the sheet alone");
            Assert.AreEqual(StyleKeyword.Null, panel.style.backgroundColor.keyword);

            presses.Land(panel, new LandFeel(), Growth.Up);
            After(0.05);
            yield return Frames();
            Assert.AreEqual(0f, panel.resolvedStyle.backgroundColor.a, "its own colour is hidden");
            // Away and back in one frame, so that no style is updated in between.
            switch (how)
            {
                case 0:
                    panel.RemoveFromHierarchy();
                    page.Add(panel);
                    break;
                case 1:
                    page.RemoveFromHierarchy();
                    root.Add(page);
                    break;
                default:
                    page.RemoveFromHierarchy();
                    presses.Dispose();
                    root.Add(page);
                    WatchPresses(off, page);
                    break;
            }

            presses.Land(panel, new LandFeel(), Growth.Up);
            yield return Frames();
            var picture = Read(screen);
            Assert.AreEqual(255, At(picture, new Vector2Int(138, 60)).r, 3, "its face");
            Assert.AreEqual(255, At(picture, new Vector2Int(138, 117)).g, 3, "its lower edge");
            After(1);
            Assert.AreEqual(StyleKeyword.Null, panel.style.backgroundColor.keyword, "the sheet's again");
            Assert.AreEqual(StyleKeyword.Null, panel.style.borderBottomColor.keyword);
            yield return Frames();
            Assert.AreEqual(Color.red, panel.resolvedStyle.backgroundColor);
        }

        [UnityTest]
        public IEnumerator Landing_GivesThePanelItsColoursBack_EvenOverAndOver()
        {
            var panel = Panel(200f);
            panel.style.backgroundColor = Color.red;
            yield return null;
            for (var i = 0; i < 2; i++)
            {
                presses.Land(panel, new LandFeel(), Growth.Up);
                After(0.05);
                Assert.AreEqual(0f, panel.style.backgroundColor.value.a, "drawn bent instead");
                yield return null;
                presses.Land(panel, new LandFeel(), Growth.Up);
                After(0.05);
                Assert.IsTrue(presses.Moving);
                After(1);
                Assert.AreEqual(Color.red, panel.style.backgroundColor.value);
                Assert.AreEqual(StyleKeyword.Null, panel.style.borderBottomColor.keyword);
                Assert.IsFalse(presses.Moving);
            }

            presses.Land(panel, new LandFeel(), Growth.Up);
            panel.RemoveFromHierarchy();
            After(0);
            Assert.AreEqual(Color.red, panel.style.backgroundColor.value, "removed halfway");
            Assert.IsNull(panel.generateVisualContent, "and as it was");
            Assert.IsEmpty(reports);
        }

        [Test]
        public void TheHollow_StaysInsideTheRoundedFace_AsCloseToTheFingerAsFits()
        {
            foreach (var size in new Vector2[] { new(264f, 44f), new(48f, 44f), new(200f, 120f), new(20f, 12f) })
            {
                var radius = Dent.RadiusIn(size, 21f);
                foreach (var corner in new[] { 0f, 16f, 28f })
                {
                    for (var x = -10f; x <= size.x + 10f; x += 5f)
                    {
                        for (var y = -10f; y <= size.y + 10f; y += 5f)
                        {
                            var at = Dent.Fit(new Vector2(x, y), size, corner, radius);
                            Assert.That(at.x, NUnit.Framework.Is.InRange(radius + 1.99f, size.x - radius - 1.99f));
                            Assert.That(at.y, NUnit.Framework.Is.InRange(radius + 0.99f, size.y - radius - 0.99f));
                        }
                    }
                }
            }

            var free = new Vector2(80f, 55f);
            Near(free, Dent.Fit(free, new Vector2(200f, 120f), 16f, 21f), "under the finger where there is room");
            var tucked = Dent.Fit(Vector2.zero, new Vector2(200f, 120f), 40f, 21f);
            Assert.LessOrEqual(Vector2.Distance(tucked, new Vector2(40f, 40f)) + 21f, 40f, "inside a round corner");
        }

        [UnityTest]
        public IEnumerator TheHollow_IsUnderAFingerOnly_BelowTheWords_AndGoesWithThePress()
        {
            var button = Add();
            button.text = "Words";
            var words = button.generateVisualContent;
            yield return null;
            var press = new Press(button, (_, _) => { });
            press.Use(button);
            Assert.AreEqual("Draw", button.generateVisualContent.GetInvocationList()[0].Method.Name, "first, so below");
            press.Down(feel, 0, null);
            press.Tick(0.05);
            Assert.AreEqual(0f, press.Hollow.Radius, "a key");
            press.Finish();

            press.Down(feel, 1, button.LocalToWorld(new Vector2(60f, 20f)));
            press.Tick(1.08);
            Assert.AreEqual(19f, press.Hollow.Radius);
            Near(new Vector2(60f, 20f), press.Hollow.At, "where the finger is");
            yield return null;
            press.Finish();
            Assert.AreEqual(0f, press.Hollow.Radius);
            press.Close();
            Assert.AreEqual(words, button.generateVisualContent, "as it was");
        }

        [UnityTest]
        public IEnumerator AButtonOnALandingPanel_Works_AndAPressOnTheLandingItselfWins()
        {
            var panel = Panel(200f);
            var button = Add(panel);
            var other = Add();
            yield return null;
            presses.Land(panel, new LandFeel(), Growth.Up);
            presses.Land(other, new LandFeel(), Growth.Right);
            After(0.04);
            Down(button);
            Up(button);
            Assert.AreEqual(1, clicks);
            Down(other);
            After(0.08);
            Assert.AreEqual(0.9f, Scale(other).y, 0.001f);
            presses.Land(other, new LandFeel(), Growth.Right);
            After(0.5);
            Assert.Less(Scale(other).y, 0.9f, "still held");
            Up(other);
            After(0.01);
            After(0.5);
            AssertRests(other);
            AssertRests(panel);
        }

        [UnityTest]
        public IEnumerator AFrame_AllocatesNothing_AndTheTimerRests()
        {
            var button = Add();
            yield return null;
            Down(button);
            After(0.01);
            Assert.That(() =>
            {
                now += 0.01;
                presses.Tick();
            }, Is.Not.AllocatingGCMemory());
            Up(button);
            After(0.1);
            After(0.5);
            Assert.IsFalse(presses.Moving);
        }

        // Unity keeps this to itself.
        private static bool NeedsLayout(VisualElement element)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var node = typeof(VisualElement).GetField("m_LayoutNode", hidden)?.GetValue(element);
            var dirty = node?.GetType().GetProperty("IsDirty", hidden);
            Assert.IsNotNull(dirty, "Unity changed its layout nodes");
            return (bool)dirty.GetValue(node);
        }

        private static int Allocations(System.Action work)
        {
            var recorder = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            recorder.enabled = false;
            recorder.FilterToCurrentThread();
            recorder.enabled = true;
            work();
            recorder.enabled = false;
            var count = recorder.sampleBlockCount;
            recorder.CollectFromAllThreads();
            return count;
        }

        // A panel of one pixel for each point, over black.
        private RenderTexture Screen()
        {
            var settings = (PanelSettings)made.Find(item => item is PanelSettings);
            var screen = Make(new RenderTexture(320, 240, 24));
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.targetTexture = screen;
            settings.clearColor = true;
            settings.colorClearValue = Color.black;
            return screen;
        }

        private static IEnumerator Frames()
        {
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }
        }

        private Color32[] Read(RenderTexture screen)
        {
            var last = RenderTexture.active;
            RenderTexture.active = screen;
            var picture = Make(new Texture2D(screen.width, screen.height, TextureFormat.RGBA32, false));
            picture.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0);
            RenderTexture.active = last;
            return picture.GetPixels32();
        }

        // From the top, as in the panel.
        private static Color32 At(Color32[] picture, Vector2Int point)
        {
            return picture[(239 - point.y) * 320 + point.x];
        }

        private Button Worded(string words, VisualElement parent)
        {
            var button = new Button(() => clicks++) { text = words };
            button.style.unityFontDefinition = FontDefinition.FromFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            button.style.fontSize = 16f;
            button.style.unityTextAlign = TextAnchor.MiddleCenter;
            button.style.alignSelf = Align.FlexStart;
            parent.Add(button);
            return button;
        }

        private void Send(bool down, Vector2 position, bool byTouch)
        {
            if (byTouch)
            {
                var touch = new Touch { position = position, phase = down ? TouchPhase.Began : TouchPhase.Ended };
                Send(down ? PointerDownEvent.GetPooled(touch) : PointerUpEvent.GetPooled(touch));
                return;
            }

            var mouse = Mouse(down ? EventType.MouseDown : EventType.MouseUp, position);
            Send(down ? PointerDownEvent.GetPooled(mouse) : PointerUpEvent.GetPooled(mouse));
        }

        private void Slide(bool byPen, TouchPhase phase, Vector2 position)
        {
            var touch = new Touch { position = position, phase = phase };
            var pen = new PenData
            {
                position = position, pressure = 1f, penStatus = PenStatus.Contact,
                contactType = phase == TouchPhase.Began ? PenEventType.PenDown
                    : phase == TouchPhase.Ended ? PenEventType.PenUp : PenEventType.NoContact
            };
            Send(phase switch
            {
                TouchPhase.Began => byPen ? PointerDownEvent.GetPooled(pen) : PointerDownEvent.GetPooled(touch),
                TouchPhase.Moved => byPen ? PointerMoveEvent.GetPooled(pen) : PointerMoveEvent.GetPooled(touch),
                TouchPhase.Canceled => byPen ? PointerCancelEvent.GetPooled(pen) : PointerCancelEvent.GetPooled(touch),
                _ => (EventBase)(byPen ? PointerUpEvent.GetPooled(pen) : PointerUpEvent.GetPooled(touch))
            });
        }

        private T Make<T>(T item) where T : Object
        {
            made.Add(item);
            return item;
        }

        private void WatchPresses(PressFeel disabledFeel, VisualElement pressRoot = null, bool listenForLocked = true)
        {
            presses = new Presses(pressRoot ?? root, feel, disabledFeel, () => now);
            presses.Pressed += (_, source) => reports.Add(source);
            if (listenForLocked)
            {
                presses.Locked += (control, source) => locked.Add((control, source));
            }
        }

        private Button DisabledButton(VisualElement parent = null)
        {
            var button = Add(parent);
            button.SetEnabled(false);
            return button;
        }

        private Button Add(VisualElement parent = null)
        {
            var button = new Button(() => clicks++);
            button.style.width = 100f;
            button.style.height = 40f;
            button.style.flexShrink = 0f;
            (parent ?? root).Add(button);
            return button;
        }

        private VisualElement Panel(float height)
        {
            var panel = new VisualElement();
            panel.style.width = 236f;
            panel.style.height = height;
            panel.style.flexShrink = 0f;
            root.Add(panel);
            return panel;
        }

        private Button Button(Vector2 position)
        {
            var element = root.panel.Pick(position);
            return element as Button ?? element?.GetFirstAncestorOfType<Button>();
        }

        private static Vector2 Scale(VisualElement element)
        {
            var scale = element.style.scale;
            return scale.keyword == StyleKeyword.Undefined ? (Vector2)scale.value.value : Vector2.one;
        }

        private static void Near(Vector2 expected, Vector2 actual, string message)
        {
            Assert.Less(Vector2.Distance(expected, actual), 0.01f, $"{message}: {expected} is {actual}");
        }

        private static void AssertRests(VisualElement element)
        {
            Assert.AreEqual(StyleKeyword.Null, element.style.scale.keyword);
            Assert.AreEqual(StyleKeyword.Null, element.style.transformOrigin.keyword);
            Assert.IsFalse(element.ClassListContains(Presses.PressedClass));
        }

        private void After(double seconds)
        {
            now += seconds;
            presses.Tick();
        }

        private void Down(VisualElement element)
        {
            Send(PointerDownEvent.GetPooled(Mouse(EventType.MouseDown, element.worldBound.center)));
        }

        private void Up(VisualElement element)
        {
            Send(PointerUpEvent.GetPooled(Mouse(EventType.MouseUp, element.worldBound.center)));
        }

        private void Touch(VisualElement element, int finger, TouchPhase phase)
        {
            var touch = new Touch { fingerId = finger, position = element.worldBound.center, phase = phase };
            Send(phase == TouchPhase.Began ? PointerDownEvent.GetPooled(touch) : PointerUpEvent.GetPooled(touch));
        }

        private void SendTapEvent(bool down, Vector2 position, string pointer)
        {
            if (pointer == "pen")
            {
                Slide(true, down ? TouchPhase.Began : TouchPhase.Ended, position);
            }
            else
            {
                Send(down, position, pointer == "touch");
            }
        }

        private static void Submit(VisualElement element)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = element;
            element.SendEvent(submit);
        }

        private static Event Mouse(EventType type, Vector2 position)
        {
            return new Event { type = type, mousePosition = position, button = 0, clickCount = 1 };
        }

        private void Send(EventBase evt)
        {
            using (evt)
            {
                root.panel.visualTree.SendEvent(evt);
            }
        }
    }
}
