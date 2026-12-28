// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System.Collections;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        void CheckMirror()
        {
            Color32[] Sample(bool flipped)
            {
                current.View.Set(Vector2.zero, 1.24f, 0, flipped);
                current.View.Apply(lens);
                lens.Render();
                var frame = ReadFrame();
                try { return frame.GetPixels32(); }
                finally { Destroy(frame); }
            }

            var original = Sample(false);
            var mirror = Sample(true);
            int width = surface.width;
            long difference = 0;
            int changed = 0;
            for (int i = 0; i < original.Length; i++)
            {
                var a = original[i];
                var b = mirror[i + width - 1 - 2 * (i % width)];
                int error = Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
                difference += error;
                if (error > 36) changed++;
            }
            float mean = difference / (3f * original.Length);
            Debug.Log(System.FormattableString.Invariant($"PROBE_MIRROR {current.Info.Key} mae={mean:F5} changed={changed}/{original.Length}"));
            current.View.Reset();
            current.View.Apply(lens);
        }

        IEnumerator CheckView()
        {
            bool silent = mute, opening = current.Actor.Opening;
            ViewShortcut(KeyCode.E);
            Expect(editing && current.Actor.Opening == opening, "editing preserves intro or idle");
            EditView(new Vector2(100, 120), true, true, false, true, false, 0, false);
            OnApplicationFocus(false);
            Expect(!pan && !skipPrompt, "view gesture cancelled on focus loss");
            ViewShortcut(KeyCode.E);
            current.Actor.Skip();
            deck.Visible = true;
            yield return new WaitForSecondsRealtime(.45f);
            var tool = Control(2);
            tool.y = Screen.height - tool.y;
            Expect(!HideControls && deck.Blocks(tool), "visible dock before edit");
            yield return Capture("view-dock-before");
            var idle = current.Actor.Lead.AnimationState.GetCurrent(0);
            float before = idle?.TrackTime ?? 0;
            yield return ClickPanel(Control(2));
            yield return new WaitForSecondsRealtime(.45f);
            Expect(idle == null || idle.TrackTime > before, "idle moves while editing");
            Expect(editing && HideControls && !paused && mute == silent,
                "editing hides dock and preserves playback");
            yield return Capture("view-dock-edit");
            Expect(Deck.OverEditPanel(new Vector2(Deck.EditPanel.center.x * Deck.UiScale,Screen.height - Deck.EditPanel.center.y * Deck.UiScale)), "edit toolbar capture");
            bool mirrorBefore = current.View.Flipped;
            yield return PanelEvent(EventType.MouseDown,Pixel(Deck.EditTool(0)));
            yield return PanelEvent(EventType.MouseUp,Pixel(Deck.EditTool(1)));
            Expect(editing && current.View.Flipped == mirrorBefore, "cancel cross-button release in editor");
            Expect(PointerFree(tool) && !Deck.OverEditPanel(tool), "old camera button is now available for panning");
            EditView(tool,PointerFree(tool),true,false,true,false,0,false);
            EditView(tool+new Vector2(22,8),true,false,false,false,false,0,false);
            Vector2 adjusted = current.View.Position;
            Expect(adjusted.sqrMagnitude > .0001f && !pan, "drag from the former toolbar");
            yield return PanelKey(KeyCode.Escape);
            Expect(!editing && current.View.Position == adjusted, "escape keeps adjusted view");
            yield return new WaitForSecondsRealtime(.39f);
            yield return ClickPanel(Control(2));
            yield return ClickPanel(Pixel(Deck.EditTool(1)));
            Expect(editing && current.View.Position == Vector2.zero,"reset after reopening editor");
            Debug.Log($"PROBE_EDIT_PAN tool={tool} offset={adjusted} retained=True");
            yield return ClickPanel(Pixel(Deck.EditTool(0)));
            Expect(current.View.Flipped != mirrorBefore && editing, "mirror in place");
            yield return ClickPanel(Pixel(Deck.EditTool(0)));
            yield return ClickPanel(Pixel(Deck.EditTool(2)));
            yield return new WaitForSecondsRealtime(.45f);
            Expect(!editing && !HideControls && deck.Visible && deck.Blocks(tool), "restore dock after edit");
            yield return Capture("view-dock-after");
            Pause();
            viewNotice = float.NegativeInfinity;
            deck.Visible = false;
            var view = current.View;
            var shift = new Vector2(.2f, -.1f);
            float unit = Screen.height / (2 * SceneView.HalfHeight(lens));
            Vector2 center = new Vector2(Screen.width, Screen.height) / 2;
            IEnumerator Shot(string name, Vector2 position, float scale, float angle, bool flip)
            {
                view.Set(position, scale, angle, flip);
                view.Apply(lens);
                yield return null;
                var p = new Vector3(.3f, .1f, 0);
                Vector2 rotated = Quaternion.Euler(0, 0, angle) * p;
                if (flip) rotated.x = -rotated.x;
                var world = current.Placement.TransformPoint(p * 1080);
                var projected = lens.WorldToScreenPoint(world);
                Expect(Vector2.Distance(projected, center + (rotated * scale + position) * unit) < .01f &&
                    Vector3.Distance(lens.ScreenToWorldPoint(projected), world) < .001f &&
                    Mathf.Approximately(lens.orthographicSize, SceneView.HalfHeight(lens)), "view projection " + name);
                yield return Capture("view-" + name);
            }
            yield return Shot("base", Vector2.zero, 1, 0, false);
            yield return Shot("shift", shift, 1, 0, false);
            yield return Shot("scale", Vector2.zero, 1.25f, 0, false);
            yield return Shot("rotate", Vector2.zero, 1, 15, false);
            yield return Shot("flip", Vector2.zero, 1, 0, true);
            yield return Shot("all", shift, 1.25f, 15, true);
            deck.SetDebugFrames(true);
            var pointer = current.Pointer;
            Expect(!pointer.DebugDragBoxes.Any(b => b.name == "EyeIK"), "gaze area hidden in debug view");
            if (current.Info.Key is "Scenario/1100001" or "Scenario/5100001")
            {
                var box = pointer.DebugDragBoxes.SingleOrDefault(b => b.name == "HairPatIK");
                Expect(box && box.gameObject.activeInHierarchy && !pointer.DragZone(box.transform.TransformPoint(box.center)),
                    "show the hair collider without enabling a missing drag animation");
            }
            yield return Capture("view-debug-all");
            yield return Shot("debug-rotate", Vector2.zero, 1.24f, 15, false);
            yield return Shot("debug-flip", Vector2.zero, 1.24f, 0, true);
            yield return Shot("debug", Vector2.zero, 1.24f, 0, false);
            yield return Shot("debug-small", Vector2.zero, .6f, 0, false);
            yield return Shot("debug-angle", Vector2.zero, .6f, 25, false);
            deck.SetDebugFrames(false);
            yield return Shot("origin", Vector2.zero, 1.24f, 0, false);
            ViewShortcut(KeyCode.E);
            EditView(center, true, true, false, true, false, 0, false);
            EditView(center + shift * unit, true, false, false, false, false, 0, false);
            EditView(center, true, false, true, false, true, 0, true);
            EditView(center + Vector2.up * 25, true, false, false, false, false, 1, true);
            ViewShortcut(KeyCode.M);
            Expect(view.Position == shift && Mathf.Abs(view.Scale - 1.29f) < .001f && view.Angle == 2 &&
                view.Flipped && mute == silent && paused && !pan && !resizing, "edit operations and precision");
            EditView(center, false, true, false, true, false, 1, false);
            Expect(!pan && view.Angle == 2, "ignore gesture over UI");
            var locale = deck.Strings.Locale;
            foreach (string code in new[] { "zh", "zh-TW", "ja", "en" })
            {
                Expect(deck.ChangeLanguage(library, code), "view locale " + code);
                viewNotice = Time.unscaledTime - 1;
                yield return Capture("view-edit-" + code);
            }
            Expect(deck.ChangeLanguage(library, locale), "reset view locale");
            ViewShortcut(KeyCode.R);
            Expect(view.Position == Vector2.zero && !view.Flipped && view.Angle == 0 && view.Scale == 1.24f &&
                paused && !current.Actor.Opening && editing && HideControls, "reset without replay");
            foreach (bool moving in new[] { true, false })
            {
                var end = center + new Vector2(12, 10);
                EditView(center, true, moving, !moving, moving, !moving, 0, false);
                if (!HandleViewKey(KeyCode.M))
                    EditView(end, true, false, false, false, false, 0, false);
                bool released = !pan && !resizing;
                var position = view.Position;
                float scale = view.Scale;
                EditView(end + new Vector2(42, 21), true, false, false, false, false, 0, false);
                string action = moving ? "pan" : "zoom";
                Debug.Log($"PROBE_MIRROR_RELEASE {action} released={released} x={position.x:F5} y={position.y:F5} scale={scale:F3} afterX={view.Position.x:F5} afterY={view.Position.y:F5} afterScale={view.Scale:F3}");
                Expect(released && view.Flipped && view.Position == position && view.Scale == scale &&
                    (moving ? position == (end - center) / unit && scale == 1.24f :
                        position == Vector2.zero && Mathf.Approximately(scale, 1.34f)), "mirror on release " + action);
                ViewShortcut(KeyCode.R);
            }
            EditView(center, true, true, false, true, false, 0, false);
            if (!HandleViewKey(KeyCode.M))
                EditView(center + shift * unit, true, false, false, true, false, 0, false);
            Expect(pan && view.Flipped && view.Position == shift, "mirror keeps dragging");
            Expect(HandleViewKey(KeyCode.R) && !pan && !view.Flipped && view.Position == Vector2.zero,
                "reset cancels mirrored drag");
            ViewShortcut(KeyCode.E);
            viewNotice = Time.unscaledTime - 1;
            yield return Capture("view-exit");
            ViewShortcut(KeyCode.M);
            Expect(!editing && !deck.Visible && !view.Flipped && mute == silent, "leave hidden dock hidden");
            Pause();
            if (current.Info.Key == "Home/10088")
            {
                var hair = current.Pointer.Zones.Single(b => b.name == "HairPatIK");
                Vector3 world = hair.transform.TransformPoint(hair.center);
                var point = lens.WorldToScreenPoint(world);
                HandlePress(point, true, true, false);
                yield return new WaitForSeconds(.15f);
                HandlePress(point, true, false, false);
                Expect(current.Pointer.Dragging, "active drag before edit");
                ViewShortcut(KeyCode.E);
                Expect(!current.Pointer.Dragging && !current.Pointer.Target, "edit releases drag");
                ViewShortcut(KeyCode.M);
                ViewShortcut(KeyCode.E);
                point.x = Screen.width - point.x;
                HandlePress(point, true, true, false);
                Expect(current.Pointer.Target == hair.GetComponent<SpineDragIK>(), "mirrored hair hit");
                yield return new WaitForSeconds(.15f);
                HandlePress(point + Vector3.right * 20, true, false, false);
                Expect(current.Pointer.Dragging, "mirrored hair drag");
                if (!ViewShortcut(KeyCode.M)) HandlePress(point, true, false, true);
                Expect(!current.Pointer.Dragging && view.Flipped && mute == silent, "Ctrl+M outside editing allows release");
                ViewShortcut(KeyCode.E);
                EditView(center, true, false, true, false, true, 0, false);
                Request(library.Find("Scenario/9000200001"));
                while (pending != null) yield return null;
                Expect(current.Info.Scenario && !editing && !resizing && !current.View.Flipped, "view isolated on switch");
            }
            Debug.Log($"PROBE_VIEW size={Screen.width}x{Screen.height} scale={view.Scale} paused={paused} editing={editing}");
        }
    }
}
#endif
