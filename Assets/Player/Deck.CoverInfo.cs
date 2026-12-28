// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal bool CoverInfoOpen { get; private set; }
        bool wasCovered, infoArmed;
        int infoDown = -1, infoHover = -1;
        string pressedWindow;
        float infoStart;

        internal void ResetCoverInfo()
        {
            wasCovered = CoverInfoOpen = infoArmed = false;
            infoDown = infoHover = -1;
            pressedWindow = null;
            infoStart = Time.unscaledTime;
        }

        void ShowInfo(bool open)
        {
            CoverInfoOpen = open;
            infoDown = infoHover = -1;
            infoStart = Time.unscaledTime;
        }

        void ObserveCover(DesktopHost.Cover state)
        {
            bool covered = state != DesktopHost.Cover.None;
            if (ShowCoverInfo && covered && !wasCovered && !CoverInfoOpen) ShowInfo(true);
            wasCovered = covered;
        }

        static float InfoScale => Mathf.Min(DockScale, Screen.width / 404f);
        float InfoShift => -(CoverInfoOpen ? 400 : 200) / 3f * Slide(Time.unscaledTime - infoStart, .4f);
        static readonly Rect InfoBackground = new(0, 30, 400, 94);

        internal Rect InfoBounds()
        {
            float scale = InfoScale;
            return new Rect(Screen.width * .5f + (InfoBackground.x - 200) * scale,
                (InfoBackground.y + InfoShift) * scale, InfoBackground.width * scale, InfoBackground.height * scale);
        }

        static Rect InfoFilter(int i) => new(10 + i * 95, 85, 87, 28);
        static readonly Rect InfoClose = new(365, 32, 32, 32);
        static readonly Rect InfoTab = new(175, 0, 50, 26);

        internal bool CoverPointer(DesktopHost desktop, Vector2 point, bool valid, bool pressed)
        {
            if (!ShowCoverInfo || !valid)
            {
                infoArmed = false;
                infoDown = infoHover = -1;
                return false;
            }
            var local = new Vector2((point.x - Screen.width * .5f) / InfoScale + 200,
                (Screen.height - point.y) / InfoScale - InfoShift);
            bool inside = CoverInfoOpen ? InfoBackground.Contains(local) : InfoTab.Contains(local);
            int hit = -1;
            if (!CoverInfoOpen && inside) hit = 4;
            else if (CoverInfoOpen)
            {
                if (InfoClose.Contains(local)) hit = 3;
                for (int i = 0; i < 3; i++)
                    if (InfoFilter(i).Contains(local)) hit = i;
            }
            infoHover = hit;
            bool consume = inside || infoDown >= 0;
            if (pressed && infoArmed)
            {
                infoDown = hit;
                pressedWindow = desktop.WindowHandle;
            }
            if (!pressed && infoDown >= 0)
            {
                if (hit == infoDown)
                {
                    if (hit >= 3) ShowInfo(hit == 4);
                    else if (pressedWindow == desktop.WindowHandle && desktop.ToggleWindowFilter(hit)) nextCoverage = 0;
                }
                infoDown = -1;
            }
            infoArmed = !pressed;
            return consume;
        }

        internal void DrawCoverInfo(DesktopHost desktop)
        {
            if (!ShowCoverInfo || Event.current.type != EventType.Repaint) return;
            float scale = InfoScale;
            var old = GUI.matrix;
            BeginSurface();
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * .5f - 200 * scale, InfoShift * scale, 0),
                Quaternion.identity, new Vector3(scale, scale, 1));
            try
            {
                if (!CoverInfoOpen)
                {
                    Enamel(new Rect(175, -5, 50, 30), infoHover == 4 ? Ice : WhiteGlass, infoDown == 4 ? 0 : 2);
                    UiArt.Draw(Center(InfoTab.center.x, InfoTab.center.y, 23), UiIcon.Info);
                    return;
                }
                Paint(InfoBackground, Night, 10);
                Paint(new Rect(9,30,382,2), Pool);
                string action = ShortcutLabel("过滤","過濾","Ignore","除外");
                void Column(int index, string title, string value)
                {
                    float x = 11 + index * 95;
                    bool state = index == 3;
                    Type(new Rect(x, 37, state ? 65 : 88, 21), title, 12, Sky, true, minimum: 10);
                    Type(new Rect(x, state ? 65 : 57, state ? 96 : 88, 24), string.IsNullOrEmpty(value) ? "—" : value, 13, Color.white);
                    if (state) return;
                    var button = InfoFilter(index);
                    Enamel(button, infoHover == index ? Ice : WhiteGlass, infoDown == index ? 0 : 2);
                    UiArt.Draw(Center(button.x + 16, button.center.y, 20), UiIcon.Filter);
                    Headline(new Rect(button.x + 26, button.y, button.width - 32, button.height),
                        action, 13, Ocean, TextAnchor.MiddleCenter);
                }
                Column(0,ShortcutLabel("应用名","應用程式","App","アプリ"),desktop.WindowApp);
                Column(1,ShortcutLabel("窗口句柄","視窗控點","Handle","ハンドル"),desktop.WindowHandle);
                Column(2,ShortcutLabel("类名","類別名稱","Class","クラス"),desktop.WindowClass);
                Column(3,ShortcutLabel("遮挡","遮蔽","Cover","遮蔽"),
                    CoverState == DesktopHost.Cover.Full ? FullyCovered :
                    CoverState == DesktopHost.Cover.Partial ? PartlyCovered : ShortcutLabel("无遮挡","未遮蔽","None","なし"));
                if (infoHover == 3) Paint(InfoClose, Slate, 8);
                UiArt.Draw(Center(InfoClose.center.x, InfoClose.center.y, infoDown == 3 ? 18 : 22), UiIcon.Close, tint:Color.white);
            }
            finally { GUI.matrix = old; }
        }
    }
}
