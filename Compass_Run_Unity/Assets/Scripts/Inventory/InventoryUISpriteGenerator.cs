using UnityEngine;

namespace CompassRun.Inventory
{
    public enum InventoryItemIconType
    {
        Generic = 0,
        Compass = 1,
        Map = 2,
        Whistle = 3,
        Spray = 4,
        Ring = 5,
        Water = 6
    }

    /// <summary>
    /// Generates crisp, anti-aliased SDF textures and sprites for the Roblox-inspired
    /// glassmorphism Inventory Hotbar (rounded square tiles, borders, dock tray, and
    /// minimalist vector-style item icons matching Compass Run's Survival HUD aesthetic).
    /// </summary>
    public static class InventoryUISpriteGenerator
    {
        private static Sprite cachedSlotBg;
        private static Sprite cachedSlotBorder;
        private static Sprite cachedDockBg;
        private static Sprite cachedDockBorder;
        private static Sprite cachedPill;
        private static Sprite cachedDot;
        private static readonly Sprite[] cachedIcons = new Sprite[7];

        public static Sprite GetRuntimeSlotBg()
        {
            if (cachedSlotBg == null)
                cachedSlotBg = CreateSprite(CreateRoundedRectTexture(128, 128, 18f), new Vector4(24f, 24f, 24f, 24f));
            return cachedSlotBg;
        }

        public static Sprite GetRuntimeSlotBorder()
        {
            if (cachedSlotBorder == null)
                cachedSlotBorder = CreateSprite(CreateRoundedRectTexture(128, 128, 18f, 3.2f, outlineOnly: true), new Vector4(24f, 24f, 24f, 24f));
            return cachedSlotBorder;
        }

        public static Sprite GetRuntimeDockBg()
        {
            if (cachedDockBg == null)
                cachedDockBg = CreateSprite(CreateRoundedRectTexture(128, 128, 22f), new Vector4(28f, 28f, 28f, 28f));
            return cachedDockBg;
        }

        public static Sprite GetRuntimeDockBorder()
        {
            if (cachedDockBorder == null)
                cachedDockBorder = CreateSprite(CreateRoundedRectTexture(128, 128, 22f, 2.2f, outlineOnly: true), new Vector4(28f, 28f, 28f, 28f));
            return cachedDockBorder;
        }

        public static Sprite GetRuntimePill()
        {
            if (cachedPill == null)
                cachedPill = CreateSprite(CreateRoundedRectTexture(64, 64, 16f), new Vector4(18f, 12f, 18f, 12f));
            return cachedPill;
        }

        public static Sprite GetRuntimeDot()
        {
            if (cachedDot == null)
                cachedDot = CreateSprite(CreateCircleTexture(48), Vector4.zero);
            return cachedDot;
        }

        public static Sprite GetRuntimeIcon(InventoryItemIconType iconType)
        {
            int idx = (int)iconType;
            if (idx < 0 || idx >= cachedIcons.Length)
                idx = 0;

            if (cachedIcons[idx] == null)
                cachedIcons[idx] = CreateSprite(CreateIconTexture((InventoryItemIconType)idx, 96), Vector4.zero);

            return cachedIcons[idx];
        }

        public static Texture2D CreateIconTexture(InventoryItemIconType iconType, int size = 96)
        {
            switch (iconType)
            {
                case InventoryItemIconType.Compass: return CreateCompassIconTexture(size);
                case InventoryItemIconType.Map: return CreateMapIconTexture(size);
                case InventoryItemIconType.Whistle: return CreateWhistleIconTexture(size);
                case InventoryItemIconType.Spray: return CreateSprayIconTexture(size);
                case InventoryItemIconType.Ring: return CreateRingIconTexture(size);
                case InventoryItemIconType.Water: return CompassRun.Survival.SurvivalUISpriteGenerator.CreateWaterDropIconTexture(size);
                default: return CreateGenericItemIconTexture(size);
            }
        }

        public static Texture2D CreateRoundedRectTexture(int width, int height, float cornerRadius, float borderThickness = 0f, bool outlineOnly = false)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;
            float maxExtentX = halfW - 1.5f;
            float maxExtentY = halfH - 1.5f;
            float radius = Mathf.Clamp(cornerRadius, 1f, Mathf.Min(maxExtentX, maxExtentY));
            float aa = 1.25f;

            var pixels = new Color[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float px = (x + 0.5f) - halfW;
                    float py = (y + 0.5f) - halfH;
                    float dist = SdRoundedBox(px, py, maxExtentX, maxExtentY, radius);

                    float alpha;
                    if (outlineOnly && borderThickness > 0f)
                    {
                        float outerAlpha = 1f - SmoothStep(-aa, aa, dist);
                        float innerAlpha = 1f - SmoothStep(-aa, aa, dist + borderThickness);
                        alpha = Mathf.Clamp01(outerAlpha - innerAlpha);
                    }
                    else
                    {
                        alpha = 1f - SmoothStep(-aa, aa, dist);
                    }

                    pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        public static Texture2D CreateCircleTexture(int size = 48)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color[size * size];
            float inv = 1f / size;
            float aa = 1.4f * inv;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * inv - 0.5f, (y + 0.5f) * inv - 0.5f);
                    float d = p.magnitude - 0.42f;
                    float alpha = 1f - SmoothStep(-aa, aa, d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Minimalist Compass icon: circular bezel, cardinal ticks, diamond needle.</summary>
        public static Texture2D CreateCompassIconTexture(int size = 96)
        {
            var tex = CreateBlankTex(size);
            var pixels = new Color[size * size];
            float inv = 1f / size;
            float aa = 1.4f * inv;

            // Rotated diamond needle pointing top-right (NE)
            Vector2 nTip = new Vector2(0.22f, 0.22f);
            Vector2 sTip = new Vector2(-0.22f, -0.22f);
            Vector2 sideA = new Vector2(-0.075f, 0.075f);
            Vector2 sideB = new Vector2(0.075f, -0.075f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * inv - 0.5f, (y + 0.5f) * inv - 0.5f);

                    float ring = Mathf.Abs(p.magnitude - 0.37f) - 0.042f;
                    float topLoop = Mathf.Abs((p - new Vector2(0f, 0.43f)).magnitude - 0.06f) - 0.024f;

                    float tickN = SdSegment(p, new Vector2(0f, 0.27f), new Vector2(0f, 0.33f)) - 0.016f;
                    float tickS = SdSegment(p, new Vector2(0f, -0.27f), new Vector2(0f, -0.33f)) - 0.016f;
                    float tickE = SdSegment(p, new Vector2(0.27f, 0f), new Vector2(0.33f, 0f)) - 0.016f;
                    float tickW = SdSegment(p, new Vector2(-0.27f, 0f), new Vector2(-0.33f, 0f)) - 0.016f;
                    float ticks = Mathf.Min(Mathf.Min(tickN, tickS), Mathf.Min(tickE, tickW));

                    float needleNorth = SdTriangle(p, nTip, sideA, sideB);
                    float needleSouth = SdTriangle(p, sTip, sideB, sideA);
                    float centerHole = p.magnitude - 0.036f;

                    float d = Mathf.Min(Mathf.Min(ring, topLoop), ticks);
                    d = Mathf.Min(d, Mathf.Max(needleNorth, -centerHole));

                    float southAlpha = (1f - SmoothStep(-aa, aa, Mathf.Max(needleSouth, -centerHole))) * 0.48f;
                    float mainAlpha = 1f - SmoothStep(-aa, aa, d);
                    float alpha = Mathf.Clamp01(Mathf.Max(mainAlpha, southAlpha));

                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Minimalist 3-fold Trail Map icon with clean fold panels and route hint.</summary>
        public static Texture2D CreateMapIconTexture(int size = 96)
        {
            var tex = CreateBlankTex(size);
            var pixels = new Color[size * size];
            float inv = 1f / size;
            float aa = 1.4f * inv;

            // 3 skewed vertical panels simulating a folded paper trail map
            Vector2 p0 = new Vector2(-0.38f, -0.25f);
            Vector2 p1 = new Vector2(-0.13f, -0.31f);
            Vector2 p2 = new Vector2(0.13f, -0.23f);
            Vector2 p3 = new Vector2(0.38f, -0.29f);

            Vector2 t0 = new Vector2(-0.38f, 0.29f);
            Vector2 t1 = new Vector2(-0.13f, 0.23f);
            Vector2 t2 = new Vector2(0.13f, 0.31f);
            Vector2 t3 = new Vector2(0.38f, 0.25f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * inv - 0.5f, (y + 0.5f) * inv - 0.5f);

                    float leftPanel = SdQuad(p, p0, p1, t1, t0);
                    float midPanel = SdQuad(p, p1, p2, t2, t1);
                    float rightPanel = SdQuad(p, p2, p3, t3, t2);
                    float mapBody = Mathf.Min(leftPanel, Mathf.Min(midPanel, rightPanel));

                    // Clean fold creases carved out subtly
                    float fold1 = SdSegment(p, new Vector2(-0.13f, -0.32f), new Vector2(-0.13f, 0.24f)) - 0.022f;
                    float fold2 = SdSegment(p, new Vector2(0.13f, -0.24f), new Vector2(0.13f, 0.32f)) - 0.022f;

                    // Subtle carved trail path across the map
                    float trail1 = SdSegment(p, new Vector2(-0.27f, -0.10f), new Vector2(-0.02f, 0.07f)) - 0.020f;
                    float trail2 = SdSegment(p, new Vector2(-0.02f, 0.07f), new Vector2(0.24f, -0.05f)) - 0.020f;
                    float pinDot = (p - new Vector2(0.24f, -0.05f)).magnitude - 0.048f;
                    float carve = Mathf.Min(Mathf.Min(fold1, fold2), Mathf.Min(Mathf.Min(trail1, trail2), pinDot));

                    float bodyAlpha = 1f - SmoothStep(-aa, aa, mapBody);
                    float carveAlpha = 1f - SmoothStep(-aa, aa, carve);
                    float alpha = Mathf.Clamp01(bodyAlpha * (1f - carveAlpha * 0.72f));

                    // Slight brightness difference on center fold for depth
                    float midAlpha = 1f - SmoothStep(-aa, aa, midPanel);
                    float shade = Mathf.Lerp(1f, 0.84f, midAlpha);

                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Minimalist Whistle icon: round chamber, mouthpiece, lanyard ring, sound waves.</summary>
        public static Texture2D CreateWhistleIconTexture(int size = 96)
        {
            var tex = CreateBlankTex(size);
            var pixels = new Color[size * size];
            float inv = 1f / size;
            float aa = 1.4f * inv;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * inv - 0.5f, (y + 0.5f) * inv - 0.5f);

                    // Circular whistle chamber on left-bottom
                    float chamber = (p - new Vector2(-0.08f, -0.08f)).magnitude - 0.21f;
                    float peaHole = (p - new Vector2(-0.08f, -0.08f)).magnitude - 0.075f;

                    // Mouthpiece extending to top-right
                    float mouth = SdRoundedBox(p.x - 0.14f, p.y - 0.03f, 0.22f, 0.085f, 0.03f);

                    // Notch cutout on top of mouthpiece
                    float notch = SdRoundedBox(p.x - 0.11f, p.y - 0.115f, 0.055f, 0.038f, 0.01f);

                    // Lanyard ring on left
                    float lanyard = Mathf.Abs((p - new Vector2(-0.33f, -0.08f)).magnitude - 0.075f) - 0.025f;

                    // Small acoustic waves above notch
                    float wave1 = SdSegment(p, new Vector2(0.06f, 0.22f), new Vector2(0.03f, 0.34f)) - 0.022f;
                    float wave2 = SdSegment(p, new Vector2(0.18f, 0.22f), new Vector2(0.24f, 0.32f)) - 0.022f;

                    float body = Mathf.Min(chamber, mouth);
                    body = Mathf.Max(body, -peaHole);
                    body = Mathf.Max(body, -notch);

                    float d = Mathf.Min(body, Mathf.Min(lanyard, Mathf.Min(wave1, wave2)));
                    float alpha = 1f - SmoothStep(-aa, aa, d);

                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Minimalist Bear Spray canister icon with nozzle and mist dots.</summary>
        public static Texture2D CreateSprayIconTexture(int size = 96)
        {
            var tex = CreateBlankTex(size);
            var pixels = new Color[size * size];
            float inv = 1f / size;
            float aa = 1.4f * inv;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * inv - 0.5f, (y + 0.5f) * inv - 0.5f);

                    // Canister cylinder body (slightly shifted left to leave room for spray mist)
                    float body = SdRoundedBox(p.x + 0.10f, p.y + 0.09f, 0.145f, 0.255f, 0.048f);
                    // Shoulder / neck
                    float shoulder = SdRoundedBox(p.x + 0.10f, p.y - 0.19f, 0.095f, 0.065f, 0.03f);
                    // Nozzle head
                    float nozzle = SdRoundedBox(p.x + 0.085f, p.y - 0.295f, 0.072f, 0.055f, 0.02f);
                    // Label stripe cutout across canister
                    float labelBand = SdRoundedBox(p.x + 0.10f, p.y + 0.09f, 0.10f, 0.10f, 0.02f);

                    // Spray mist cone (3 crisp droplets radiating right)
                    float mist1 = (p - new Vector2(0.11f, 0.295f)).magnitude - 0.032f;
                    float mist2 = (p - new Vector2(0.24f, 0.345f)).magnitude - 0.038f;
                    float mist3 = (p - new Vector2(0.26f, 0.235f)).magnitude - 0.035f;
                    float mist4 = (p - new Vector2(0.36f, 0.295f)).magnitude - 0.030f;
                    float mist = Mathf.Min(Mathf.Min(mist1, mist2), Mathf.Min(mist3, mist4));

                    float can = Mathf.Min(body, Mathf.Min(shoulder, nozzle));
                    float canAlpha = 1f - SmoothStep(-aa, aa, can);
                    float bandAlpha = 1f - SmoothStep(-aa, aa, labelBand);
                    float mistAlpha = 1f - SmoothStep(-aa, aa, mist);

                    float alpha = Mathf.Clamp01(Mathf.Max(canAlpha * (1f - bandAlpha * 0.42f), mistAlpha));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Minimalist Ring / Checkpoint Ring icon with top emblem diamond.</summary>
        public static Texture2D CreateRingIconTexture(int size = 96)
        {
            var tex = CreateBlankTex(size);
            var pixels = new Color[size * size];
            float inv = 1f / size;
            float aa = 1.4f * inv;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * inv - 0.5f, (y + 0.5f) * inv - 0.5f);

                    // Main ring band
                    float ring = Mathf.Abs((p - new Vector2(0f, -0.05f)).magnitude - 0.27f) - 0.068f;
                    // Small gem / clasp accent at top
                    Vector2 g = p - new Vector2(0f, 0.29f);
                    float gem = (Mathf.Abs(g.x) * 0.9f + Mathf.Abs(g.y) * 1.15f) - 0.11f;

                    float d = Mathf.Min(ring, gem);
                    float alpha = 1f - SmoothStep(-aa, aa, d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Minimalist generic item icon (clean rounded cube/crate emblem).</summary>
        public static Texture2D CreateGenericItemIconTexture(int size = 96)
        {
            var tex = CreateBlankTex(size);
            var pixels = new Color[size * size];
            float inv = 1f / size;
            float aa = 1.4f * inv;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * inv - 0.5f, (y + 0.5f) * inv - 0.5f);

                    float outer = SdRoundedBox(p.x, p.y, 0.28f, 0.28f, 0.08f);
                    float inner = SdRoundedBox(p.x, p.y, 0.16f, 0.16f, 0.04f);
                    float dot = p.magnitude - 0.075f;

                    float frame = Mathf.Max(outer, -inner);
                    float d = Mathf.Min(frame, dot);
                    float alpha = 1f - SmoothStep(-aa, aa, d);

                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        public static Sprite CreateSprite(Texture2D texture, Vector4 border)
        {
            return Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                border
            );
        }

        private static Texture2D CreateBlankTex(int size)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
        }

        private static float SdRoundedBox(float px, float py, float bx, float by, float r)
        {
            float qx = Mathf.Abs(px) - bx + r;
            float qy = Mathf.Abs(py) - by + r;
            float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
            float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outside + inside - r;
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(Vector2.Dot(ba, ba), 0.00001f));
            return (pa - ba * h).magnitude;
        }

        private static float SdTriangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;

            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Mathf.Max(Vector2.Dot(e0, e0), 0.00001f));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Mathf.Max(Vector2.Dot(e1, e1), 0.00001f));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Mathf.Max(Vector2.Dot(e2, e2), 0.00001f));

            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d = Vector2.Min(
                Vector2.Min(
                    new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                    new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));

            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }

        private static float SdQuad(Vector2 p, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            return Mathf.Min(SdTriangle(p, a, b, c), SdTriangle(p, a, c, d));
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
