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
using Display = LumaDeck.DesktopHost.Display;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal bool MonitorListVisible => settings && settingsPage == SettingsPage.Desktop && PickerVisible(0);

        internal void SetCheckScreens(Display[] screens)
        {
            RefreshMonitorOptions(screens);
            nextMonitors = double.PositiveInfinity;
        }
    }

    public sealed partial class Viewer
    {
        IEnumerator CheckMonitor()
        {
            if (Application.productName != AppIdentity.TestName || check == null || remember || desktop.Active)
            {
                Expect(false, "isolated monitor test product required");
                yield break;
            }
            Expect(!deck.AutoWallpaper && !deck.ReattachWallpaper && deck.MonitorId == "", "monitor defaults");
            var actual = DesktopHost.Displays();
            Expect(actual.Length > 0 && actual.Count(d => d.Primary) == 1 && actual[0].Primary &&
                actual.All(d => d.Bounds.width > 0 && d.Work.height > 0 && d.Id.Length > 0 && d.Name.Length > 0) &&
                actual.Select(d => d.Id).Distinct().Count() == actual.Length, "enumerate connected displays");
            Expect(DesktopHost.CheckAttachWindow(), "attach, refit, rollback and maximize restore");
            Expect(DesktopHost.CheckCoverageGeometry(), "selected work area priority");

            var main = new Rect(0, 0, 1920, 1080);
            var left = new Rect(-1280, -200, 1280, 720);
            var first = new Display("A", "Same", main, main, true);
            var second = new Display("B", "Same", left, left, false);
            var pair = new[] { first, second };
            var alone = new[] { first };
            var swapped = new[] { new Display("B", "Same", main, main, true), new Display("A", "Same", left, left, false) };
            Expect(DesktopHost.TryDisplay(pair, "", out var a) && a.Id == "A" &&
                DesktopHost.TryDisplay(swapped, "a", out var again) && again.Bounds == left &&
                !DesktopHost.TryDisplay(alone, "B", out _), "auto primary and explicit display across reorders");

            yield return ClickPanel(WindowAction(0));
            yield return new WaitForSecondsRealtime(.4f);
            yield return ClickPanel(Pixel(Deck.PreferencesTab(3)));
            // Enter the page before substituting test screens; a page change resets the poll timer.
            deck.SetCheckScreens(pair);
            var box = SettingControl(0);
            yield return ClickPanel(box);
            Expect(deck.MonitorListVisible, "open monitors");
            yield return Capture("monitors");
            yield return ClickPanel(PickerOption(2));
            Expect(deck.MonitorId == "B" && !deck.MonitorListVisible, "second monitor selected");
            yield return ClickPanel(box);
            Expect(deck.MonitorListVisible, "reopen monitors before disconnect");
            deck.SetCheckScreens(pair);
            Expect(deck.MonitorListVisible, "unchanged layout keeps picker open");
            deck.SetCheckScreens(alone);
            Expect(!deck.MonitorListVisible && deck.MonitorId == "B" && !deck.ResolveMonitor(alone, out _), "topology change closes stale list without changing preference");
            yield return Capture("monitor-missing");

            Expect(!deck.ResolveMonitor(new[] { new Display("B", "Different", left, left, false) }, out _),
                "do not redirect to another monitor when the driver reuses an ID");
            StartSettling(alone, 0);
            ObserveLayout(alone, .5);
            Expect(settling != null && problem == null, "wait one second after change");
            ObserveLayout(swapped, 1);
            ObserveLayout(swapped, 1.5);
            Expect(settling != null && problem == null, "restart stability window after rearrangement");
            ObserveLayout(swapped, 2);
            Expect(settling == null && problem == null && !desktop.Active, "stable screen resolved without real attachment");
            StartSettling(alone, 3);
            ObserveLayout(alone, 4);
            Expect(settling == null && problem == deck.MissingMonitor && !desktop.Active, "missing display stays windowed");
            problem = null;

            var many = Enumerable.Range(1, 7).Select(i => new Display("M" + i, "Test", main, main, i == 1)).ToArray();
            deck.SetCheckScreens(many);
            yield return ClickPanel(box);
            float offset = deck.PanelOffset;
            yield return PanelEvent(EventType.ScrollWheel, Pixel(deck.PickerBounds), 10);
            Expect(deck.MonitorListVisible && deck.PickerOffset > 0 && deck.PanelOffset == offset, "scroll stays in monitor menu");
            yield return Capture("monitors-scroll");
            yield return ClickPanel(PickerOption(7));
            Expect(deck.MonitorId == "M7", "last monitor option accessible");
            yield return ClickPanel(box);
            yield return PanelKey(KeyCode.Escape);
            Expect(!deck.MonitorListVisible && deck.SettingsVisible, "escape closes just the monitor list");
            deck.SetCheckScreens(pair);
            yield return ClickPanel(box);
            yield return ClickPanel(PickerOption(0));
            Expect(deck.MonitorId == "", "return to automatic selection");
            yield return ClickPanel(Pixel(Deck.DismissSettings));
            Expect(!deck.SettingsVisible, "close desktop settings");
            StartSettling(pair, 5);
            AdvanceWallpaperEntry(true, 5.2);
            Expect(settling == null && !pendingAutoWallpaper && !desktop.Active, "manual input cancels reattachment");
            StartSettling(pair, 6);
            HandleTray(TrayLeave);
            Expect(settling == null && !wallpaperMode && !desktop.Active, "tray exit cancels reattachment");
            Debug.Log($"PROBE_MONITOR connected={actual.Length} automatic={deck.MonitorId == ""} desktop={desktop.Active}");
        }
    }
}
#endif
