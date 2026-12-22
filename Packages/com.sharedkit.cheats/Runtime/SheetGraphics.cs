using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    internal static class SheetGraphics
    {
        internal static void Arrow(MeshGenerationContext context)
        {
            var pen = context.painter2D;
            var icon = context.visualElement;
            var size = icon.contentRect.size;
            pen.fillColor = icon.resolvedStyle.color;
            pen.BeginPath();
            pen.MoveTo(new Vector2(0, 0));
            pen.LineTo(new Vector2(size.x, size.y / 2));
            pen.LineTo(new Vector2(0, size.y));
            pen.ClosePath();
            pen.Fill();
        }

        internal static void Star(MeshGenerationContext context, bool filled)
        {
            var icon = context.visualElement;
            var pen = context.painter2D;
            var center = icon.contentRect.center;
            var radius = Mathf.Min(center.x, center.y) - 1;
            pen.lineWidth = 1.6f;
            pen.fillColor = pen.strokeColor = icon.resolvedStyle.color;
            pen.BeginPath();
            pen.MoveTo(center + Vector2.down * radius);
            for (var i = 1; i < 10; i++)
            {
                var angle = i * Mathf.PI / 5;
                var ray = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
                pen.LineTo(center + ray * (i % 2 == 0 ? radius : radius * 0.48f));
            }
            pen.ClosePath();
            if (filled)
            {
                pen.Fill();
            }
            pen.Stroke();
        }

        internal static void Watch(ScrollView scroll)
        {
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            var top = Shade(scroll, true);
            var bottom = Shade(scroll, false);
            var later = scroll.schedule.Execute(Measure);
            scroll.verticalScroller.valueChanged += _ => Measure();
            scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => later.ExecuteLater(0));
            scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => later.ExecuteLater(0));
            scroll.RegisterCallback<FocusInEvent>(evt =>
            {
                if (evt.target is VisualElement focused && scroll.contentContainer.Contains(focused))
                {
                    scroll.ScrollTo(focused);
                }
            });

            void Measure()
            {
                var position = scroll.scrollOffset.y;
                top.visible = position > 0.5f;
                var content = scroll.contentContainer;
                var reach = content.layout.height;
                for (var i = 0; i < content.childCount; i++)
                {
                    if (content[i].resolvedStyle.display != DisplayStyle.None)
                    {
                        reach = Mathf.Max(reach, content[i].layout.yMax);
                    }
                }
                bottom.visible = reach - scroll.contentViewport.layout.height > position + 0.5f;
            }
        }

        private static VisualElement Shade(ScrollView scroll, bool top)
        {
            var shade = new VisualElement { pickingMode = PickingMode.Ignore };
            shade.AddToClassList("cheats-fade");
            if (top)
            {
                shade.style.top = 0;
            }
            else
            {
                shade.style.bottom = 0;
            }
            shade.generateVisualContent += context => PaintShade(context, top);
            scroll.hierarchy.Add(shade);
            return shade;
        }

        private static void PaintShade(MeshGenerationContext context, bool top)
        {
            var area = context.visualElement.contentRect;
            Color32 solid = context.visualElement.resolvedStyle.color;
            var clear = solid;
            clear.a = 0;
            var mesh = context.Allocate(4, 6);
            Corner(0, 0, top ? solid : clear);
            Corner(area.width, 0, top ? solid : clear);
            Corner(area.width, area.height, top ? clear : solid);
            Corner(0, area.height, top ? clear : solid);
            mesh.SetNextIndex(0);
            mesh.SetNextIndex(1);
            mesh.SetNextIndex(2);
            mesh.SetNextIndex(0);
            mesh.SetNextIndex(2);
            mesh.SetNextIndex(3);

            void Corner(float x, float y, Color32 tint)
            {
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = tint });
            }
        }
    }
}
