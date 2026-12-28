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
        // The collider display lives below the dock, independent of the scene's post-processing.
        internal void DrawViewOverlay(Camera lens, IScenePointer pointer, bool editing, float elapsed)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.matrix;
            if (DebugFrames)
            {
                foreach (var box in pointer.Bodies) DrawZone(lens, box);
                foreach (var box in pointer.DebugDragBoxes) DrawZone(lens, box);
            }
            GUI.matrix = old;
            if (!editing && Visible && elapsed < 1.5f)
            {
                BeginSurface();
                float shift = Mathf.Max(0,elapsed-1.24f) / .26f;
                var box = NoticeLane(274,42);
                box.y -= shift * box.yMax;
                Enamel(box,Ocean,2);
                UiArt.Draw(Center(box.x+34,box.center.y,28),UiIcon.Check,tint:Sky);
                Headline(new Rect(box.x+48,box.y,box.width-71,box.height),
                    ShortcutLabel("视角已应用","視角已套用","View applied","視点を適用しました"),16,Color.white,TextAnchor.MiddleCenter);
                GUI.matrix = old;
            }
        }

        internal static Rect EditPanel => Center(UiWidth/2,UiHeight-Mathf.Clamp(UiHeight*.08f,68,92)-42,
            Mathf.Min(UiWidth*.9f,1056),84);

        internal static Rect EditTool(int index)
        {
            var bar = EditPanel;
            float width = Mathf.Clamp(bar.width*.13f,98,130);
            return new Rect(bar.xMax-16-width-(2-index)*(width+12),bar.center.y-24,width,48);
        }

        internal static bool OverEditPanel(Vector2 point) =>
            EditPanel.Contains(new Vector2(point.x,Screen.height-point.y)/UiScale);

        void ViewReadout(Rect cell, UiIcon icon, string value, string gesture)
        {
            float y = cell.center.y-12;
            float width = Mathf.Min(96,cell.width);
            float x = cell.center.x-width/2;
            UiArt.Draw(Center(x+14,y,26),icon);
            Type(new Rect(x+29,y-15,width-29,30),value,16,Ocean,true,TextAnchor.MiddleCenter);
            Type(new Rect(cell.x,cell.center.y+3,cell.width,25),gesture,14,Subtle,false,TextAnchor.MiddleCenter);
        }

        internal KeyCode DrawEditPanel(SceneView view)
        {
            BeginSurface();
            var e = Event.current;
            if (e.type == EventType.Repaint)
            {
                var bar = EditPanel;
                Surface(bar,PaperWhite,12,0);
                Weave(Grow(bar,-5),new Color32(74,155,202,20));
                var title = new Rect(bar.x+9,bar.y+9,Mathf.Clamp(bar.width*.155f,127,154),bar.height-18);
                Cut(title,Ocean);
                Paint(new Rect(title.x+11,title.y+12,4,title.height-24),Pool,2);
                UiArt.Draw(Center(title.x+31,title.y+22,28),UiIcon.Camera,tint:Color.white);
                Headline(new Rect(title.x+44,title.y+4,title.width-51,36),
                    ShortcutLabel("视角编辑","視角編輯","Camera","視点調整"),18,Color.white,TextAnchor.MiddleCenter);
                Type(new Rect(title.x+4,title.y+36,title.width-12,24),
                    ShortcutLabel("Shift 微调","Shift 微調","Shift for precision","Shift で微調整"),
                    13,e.shift ? Lemon : Sky,true,TextAnchor.MiddleCenter);

                float left = title.xMax+14;
                float step = (EditTool(0).x-left-10)/3;
                var cell = new Rect(left,bar.y,step,bar.height);
                ViewReadout(cell,UiIcon.Drag,ShortcutLabel("平移","平移","Pan","移動"),
                    ShortcutLabel("左键拖动","左鍵拖曳","Left drag","左ドラッグ"));
                cell.x += step;
                ViewReadout(cell,UiIcon.Maximize,Mathf.RoundToInt(view.Scale*100)+"%",
                    ShortcutLabel("右键缩放","右鍵縮放","Right drag","右で拡縮"));
                cell.x += step;
                ViewReadout(cell,UiIcon.Rotate,view.Angle.ToString("0.#")+"°",
                    ShortcutLabel("滚轮旋转","滾輪旋轉","Mouse wheel","ホイール回転"));
            }
            var key = KeyCode.None;
            if (Chip(EditTool(0),ShortcutLabel("镜像","鏡像","Mirror","反転"),UiIcon.Mirror,view.Flipped)) key = KeyCode.M;
            if (Chip(EditTool(1),ShortcutLabel("重置","重設","Reset","リセット"),UiIcon.Reset)) key = KeyCode.R;
            if (Chip(EditTool(2),ShortcutLabel("完成","完成","Done","完了"),UiIcon.Check,primary:true)) key = KeyCode.E;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                GUIUtility.hotControl = 0;
                key = KeyCode.E;
                e.Use();
            }
            if (key == KeyCode.E) GUIUtility.keyboardControl = 0;
            FinishSurface();
            return key;
        }

        void DrawZone(Camera lens, BoxCollider box)
        {
            if (!box.gameObject.activeInHierarchy) return;
            Vector2 Project(Vector3 point)
            {
                var pixel = lens.WorldToScreenPoint(box.transform.TransformPoint(point));
                return new Vector2(pixel.x, Screen.height - pixel.y);
            }
            var center = Project(box.center);
            var right = Project(box.center + Vector3.right * (box.size.x / 2)) - center;
            var down = Project(box.center - Vector3.up * (box.size.y / 2)) - center;
            // The original label follows the local X axis, even when mirrored.
            if (right.x * down.y < right.y * down.x) down = -down;
            float angle = Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg;
            var transform = Matrix4x4.TRS(center - right - down, Quaternion.Euler(0, 0, angle), Vector3.one);
            float width = 2 * right.magnitude, height = 2 * down.magnitude;
            float stroke = Mathf.Min(5f / 3 * DockScale, Mathf.Min(width, height) / 2);
            var red = new Color32(255, 0, 0, 217);
            // Preserve subpixel boundaries and blend in linear space, including on a rotated view.
            static void Edge(float x, float y, float w, float h)
            {
                GL.Vertex3(x, y, 0);
                GL.Vertex3(x, y + h, 0);
                GL.Vertex3(x + w, y + h, 0);
                GL.Vertex3(x + w, y, 0);
            }
            bool srgb = GL.sRGBWrite;
            GL.PushMatrix();
            try
            {
                GL.sRGBWrite = true;
                GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
                GL.MultMatrix(transform);
                if (!Canvas.GetDefaultCanvasMaterial().SetPass(0)) return;
                GL.Begin(GL.QUADS);
                GL.Color(red);
                Edge(0, 0, width, stroke);
                Edge(0, height - stroke, width, stroke);
                Edge(0, stroke, stroke, height - 2 * stroke);
                Edge(width - stroke, stroke, stroke, height - 2 * stroke);
                GL.End();
            }
            finally
            {
                GL.sRGBWrite = srgb;
                GL.PopMatrix();
            }
            GUI.matrix = transform;
            Label(new Rect(0, -14 * DockScale, 200 * DockScale, 14 * DockScale), box.name,
                Mathf.RoundToInt(10 * DockScale), red);
        }
    }
}
