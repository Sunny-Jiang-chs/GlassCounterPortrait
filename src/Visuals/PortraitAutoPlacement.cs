using System;
using UnityEngine;

namespace GlassCounterPortrait
{
    /// <summary>
    /// Automatic presentation for pictures without a manual override. Measure
    /// once per sprite, but place relative to the native resting pose, never to
    /// the current walking/idle animation or the observer camera.
    /// </summary>
    internal sealed class PortraitAutoPlacement
    {
        public const float DefaultScale = 1.4f;
        private const float LongPortraitRatio = .80f;
        private const float SeamOverlap = .04f;
        private const float HeadRoom = .06f;
        private readonly StoreUIManager store;
        private readonly PortraitContentBounds content;
        private readonly PortraitViewBounds opening;
        private readonly StoreArtGeometry geometry;
        private SpriteRenderer desk;
        private float nextProbe;
        public string LastFailureReason { get; private set; }

        public PortraitAutoPlacement(StoreUIManager store, PortraitContentBounds content,
            PortraitViewBounds opening, StoreArtGeometry geometry = null)
        {
            this.store = store;
            this.content = content;
            this.opening = opening;
            this.geometry = geometry ?? new StoreArtGeometry();
        }

        public bool TryCreate(SpriteRenderer source, float scale, out PortraitProfile profile)
        {
            return TryCreate(source, scale, source == null ? null : source.sprite, out profile);
        }

        public bool TryCreate(SpriteRenderer source, float scale, Sprite rendered, out PortraitProfile profile)
        {
            profile = PortraitProfile.Default;
            LastFailureReason = null;
            if (store == null || source == null || source.sprite == null || content == null)
                return Fail("商店或顾客立绘尚未就绪");
            StoreClientMono actor = StoreClientMono.Instance;
            // The checked native scene uses a world-space path on RightLeave.
            // Its lastSrcPosition is the stable dock point, even when the parent
            // has moved during a right-side departure. Its current position is
            // therefore unsuitable as an automatic profile origin.
            if (actor == null || actor.image != source || actor.pathRight == null ||
                source.transform.parent != actor.pathRight.transform ||
                actor.pathRight.relative || actor.pathRight.isLocal)
                return Fail("顾客尚未处于可识别的原版入场位置");
            // Portrait fitting belongs to the outside counter. An optional
            // foreground window may supply a replacement sprite and its own
            // observer framing, but neither window edge is a fitting boundary.
            Rect window;
            if (opening == null || !opening.TryGetWorldRect(out window))
                return Fail("墙面窗口开口未通过几何检查");
            if (rendered == null) rendered = source.sprite;
            if (rendered == null) return Fail("当前显示立绘为空");
            Bounds visible;
            if (!content.TryGet(rendered, out visible)) return Fail("无法测量立绘的可见主体");

            Transform transform = source.transform;
            Transform parent = transform.parent;
            Vector3 up = parent.TransformVector(transform.localRotation *
                new Vector3(0f, transform.localScale.y, 0f));
            Vector3 right = parent.TransformVector(transform.localRotation *
                new Vector3(transform.localScale.x, 0f, 0f));
            if (Mathf.Abs(up.x) > .0001f || Mathf.Abs(up.z) > .0001f ||
                Mathf.Abs(right.y) > .0001f || Mathf.Abs(up.y) < .0001f)
                return Fail("顾客立绘的场景朝向不受自动摆放支持");

            // At x324..638 the verified Desk edge becomes opaque at y269
            // on the 960x540 canvas, including compatible replacement artwork.
            // Use that opaque surface, not the
            // newly transparent front_counter or the much lower wall opening.
            // The outside counter remains the sole source of the fitting edge;
            // a window extension cannot replace its desk or wall geometry.
            if (!FindDesk()) return false;
            Sprite deskSprite = desk.sprite;
            float edgeLocalY = (540f - 269f - deskSprite.pivot.y) / deskSprite.pixelsPerUnit;
            float leftLocalX = (324f - deskSprite.pivot.x) / deskSprite.pixelsPerUnit;
            float rightLocalX = (639f - deskSprite.pivot.x) / deskSprite.pixelsPerUnit;
            Vector3 edgeLeft = desk.transform.TransformPoint(new Vector3(leftLocalX, edgeLocalY, 0f));
            Vector3 edgeRight = desk.transform.TransformPoint(new Vector3(rightLocalX, edgeLocalY, 0f));
            if (Mathf.Abs(edgeLeft.y - edgeRight.y) > .0001f)
                return Fail("柜台遮挡边不是水平线");
            float coveredBottom = edgeLeft.y - SeamOverlap;
            if (!TryPlan(rendered.bounds, visible, source.flipY,
                actor.pathRight.lastSrcPosition.y, up.y, coveredBottom,
                window.yMax - HeadRoom, scale, out profile))
                return Fail("立绘可见范围无法同时满足柜台遮挡和头顶留白");
            return true;
        }

        private bool FindDesk()
        {
            if (desk == null)
            {
                if (Time.unscaledTime < nextProbe)
                    return Fail("正在等待唯一的 Desk 场景对象");
                nextProbe = Time.unscaledTime + 1f;
                var scene = store.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded)
                    return Fail("商店场景尚未加载完成");
                int count = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (SpriteRenderer candidate in root.GetComponentsInChildren<SpriteRenderer>(true))
                        if (candidate != null && candidate.gameObject.name == "Desk")
                        {
                            desk = candidate;
                            count++;
                        }
                if (count != 1)
                {
                    desk = null;
                    return Fail("Desk 场景对象数量为 " + count + "，需要恰好一个");
                }
            }
            // A skin can replace or rename the sprite after scene creation.
            // Validate its actual covering geometry; an unsupported interim
            // sprite must not permanently disable later compatible artwork.
            if (desk.gameObject.name != "Desk" || desk.sortingOrder != 5 ||
                !desk.enabled || !desk.gameObject.activeInHierarchy)
                return Fail("Desk 对象名称、排序或可见状态不符合柜台布局");
            if (!geometry.HasDeskEdge(desk))
                return Fail("Desk 贴图未通过遮挡区域检查：" + geometry.DescribeDesk(desk));
            return true;
        }

        private bool Fail(string reason)
        {
            LastFailureReason = reason;
            return false;
        }

        internal static bool IsLongPortrait(Bounds canvas, Bounds visible)
        {
            // Compare drawn height with the sprite's full canvas width. Using
            // silhouette width mistakes narrow half-body art for a full body.
            // Transparent rows do not count, and atlas neighbors never enter.
            return Finite(canvas.size.x) && Finite(visible.size.y) &&
                canvas.size.x > .0001f && visible.size.y > 0f &&
                visible.size.y / canvas.size.x >= LongPortraitRatio;
        }

        /// <summary>Pure layout policy, independently testable from Unity rendering.</summary>
        internal static bool TryPlan(Bounds canvas, Bounds visible, bool flipY,
            float restingWorldY, float worldYPerLocalUnit, float coveredBottomWorldY,
            float maximumTopWorldY, float scale, out PortraitProfile profile)
        {
            profile = PortraitProfile.Default;
            if (!Finite(canvas.size.y) || canvas.size.y <= .0001f ||
                !Finite(visible.min.y) || !Finite(visible.max.y) ||
                !Finite(visible.size.x) || visible.size.x <= .0001f || visible.size.y <= 0f ||
                !Finite(restingWorldY) || !Finite(worldYPerLocalUnit) ||
                Math.Abs(worldYPerLocalUnit) < .0001f || !Finite(coveredBottomWorldY) ||
                !Finite(maximumTopWorldY) || maximumTopWorldY <= coveredBottomWorldY ||
                !Finite(scale) || scale < PortraitProfile.MinScale || scale > PortraitProfile.MaxScale)
                return false;
            float low = flipY ? -visible.max.y : visible.min.y;
            float high = flipY ? -visible.min.y : visible.max.y;
            float a = restingWorldY + low * scale * worldYPerLocalUnit;
            float b = restingWorldY + high * scale * worldYPerLocalUnit;
            float bottom = Math.Min(a, b), top = Math.Max(a, b);
            // Short portraits use the outside counter edge to hide their crop.
            // Long portraits retain the game's floor/dock anchor; their legs
            // naturally continue behind the counter, while the head stays in view.
            bool longPortrait = IsLongPortrait(canvas, visible);
            float down = maximumTopWorldY - top;
            // A long image normally needs only head clearance. Keep the crop
            // safety net if its entire bottom is above the counter: unusual
            // pivots or an incorrect length classification must not float.
            if (!longPortrait || bottom > coveredBottomWorldY)
                down = Math.Min(down, coveredBottomWorldY - bottom);
            down = Math.Min(0f, down);
            float offsetY = down / worldYPerLocalUnit / canvas.size.y;
            if (!Finite(offsetY)) return false;
            profile = new PortraitProfile(scale, 0f, offsetY);
            return true;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}
