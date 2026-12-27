using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Wave Race 86 — procedural menu sprite + prefab factory (OpenSpec task 6.6).
//
// Bakes the design/menu-style.md visual language into real assets, fully
// procedurally (no imported UI artwork, design.md Decision 10 "Menu visual
// system"; specs/menu-visual-design/spec.md "Shared menu theme" and
// "Original derivation"):
//
//   - 9-slice gradient plates  Plate_Green (main menu / title bars),
//     Plate_Ranking (circuit ranking plate), Plate_Preview (rider preview):
//     glossy top→bottom gradients, thin white/green double borders and a
//     subtle bevel highlight on the top edge;
//   - slider bar               Slider_Track (red→yellow→blue gradient, the
//     HANDLING/ENGINE/GRIP tuning bars, research-log 6.6) + Slider_Marker
//     (the yellow value marker);
//   - tile frames              Tile_Frame (black watercraft thumbnail with a
//     thin white border) and Tile_Frame_Selected (green border for the chosen
//     tile, menu-style.md Screen 2);
//   - helpers                  Separator_Line (subtle dark-teal ranking row
//     separator) and Backdrop_Mottle (mottled purple submenu backdrop);
//   - MenuTheme.asset          the palette ScriptableObject instance generated
//     from Scripts/UI/MenuTheme.cs defaults (menu-style.md palette table);
//   - UI prefabs               Assets/WaveRace86/UI/MenuEntry, TitleBar,
//     TuningSlider, ThumbnailTile and RankingRow — the building blocks the
//     task 6.7 screens (main menu, Watercraft Select, Circuit Ranking)
//     instantiate; this task ships the pieces, not the screens.
//
// Every sprite is written as a PNG under Assets/WaveRace86/Art/UI/Sprites/
// (imported as a plain texture) plus a `.asset` sprite created with
// Sprite.Create(..., SpriteMeshType.FullRect, border) so the 9-slice border is
// stored in the sprite asset and Image.type = Sliced keeps borders crisp.
//
// Run via:
//   unity run . --timeout 600 -- -nographics -executeMethod MenuSpriteFactory.Build \
//       -logFile /tmp/opencode/wr86-menu-sprites.log
// Idempotent: re-running overwrites sprites, prefabs and (only if missing)
// MenuTheme.asset, so hand-edited theme colors survive.

/// <summary>
/// Editor generator for the menu theme asset, the procedural 9-slice menu
/// sprites and the menu UI prefabs (task 6.6).
/// </summary>
public static class MenuSpriteFactory
{
    private const string ArtUiFolder = "Assets/WaveRace86/Art/UI";
    private const string SpriteFolder = ArtUiFolder + "/Sprites";
    private const string PrefabFolder = "Assets/WaveRace86/UI";
    private const string ThemePath = ArtUiFolder + "/MenuTheme.asset";
    private const float Ppu = 100f;

    /// <summary>Generates every menu asset; entry point for `unity run`.</summary>
    public static void Build()
    {
        EnsureFolder("Assets/WaveRace86", "UI");     // prefab root (task text)
        EnsureFolder("Assets/WaveRace86/Art", "UI");
        EnsureFolder(ArtUiFolder, "Sprites");

        MenuTheme theme = LoadOrCreateTheme();

        // --- Plates (9-slice) ------------------------------------------------
        Sprite plateGreen = BuildPlate(theme, "Plate_Green",
            theme.PlateGreenTop, theme.PlateGreenBottom);
        BuildPlate(theme, "Plate_Ranking",
            theme.RankingTealTop, theme.RankingTealBottom);
        BuildPlate(theme, "Plate_Preview",
            theme.PreviewCyanTop, theme.PreviewCyanBottom);

        // --- Tuning sliders --------------------------------------------------
        Sprite sliderTrack = BuildSliderTrack(theme);
        Sprite sliderMarker = BuildSliderMarker(theme);

        // --- Thumbnail tile frames (9-slice so any tile size keeps crisp corners)
        Sprite tileFrame = BuildTileFrame(theme, "Tile_Frame",
            theme.BorderWhite, 2);
        Color selectedGreen = Brighten(Lerp(theme.PlateGreenTop, theme.AccentLime, 0.3f), 1.25f);
        Sprite tileFrameSelected = BuildTileFrame(theme, "Tile_Frame_Selected",
            selectedGreen, 3);

        // --- Helpers ----------------------------------------------------------
        BuildSeparator(theme);
        BuildMottle(theme);

        // --- UI prefabs (task 6.7 screens instantiate these) ------------------
        BuildMenuEntryPrefab(theme, plateGreen);
        BuildTitleBarPrefab(theme, plateGreen);
        BuildTuningSliderPrefab(theme, sliderTrack, sliderMarker);
        BuildThumbnailTilePrefab(theme, tileFrame, tileFrameSelected);
        BuildRankingRowPrefab(theme, tileFrame);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[MenuSpriteFactory] Built MenuTheme.asset, 9 menu sprites and 5 UI prefabs.");
    }

    // ---------------------------------------------------------------- sprites

    /// <summary>
    /// 64×64 glossy plate: 2 px white/green double border, vertical gradient
    /// bottom→top, subtle bevel highlight on the top edge and a shadow line on
    /// the bottom edge (menu-style.md "Plates"). 9-slice border 6 px.
    /// </summary>
    private static Sprite BuildPlate(MenuTheme theme, string name, Color top, Color bottom)
    {
        const int size = 64;
        Color32[] px = new Color32[size * size];
        Color32 white = ToC32(theme.BorderWhite);
        Color32 greenLine = ToC32(Lerp(theme.PlateGreenBottom, Color.black, 0.25f));
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color32 c;
                if (x == 0 || y == 0 || x == size - 1 || y == size - 1)
                {
                    c = white;                                     // outer white border
                }
                else if (x == 1 || y == 1 || x == size - 2 || y == size - 2)
                {
                    c = greenLine;                                 // inner green border
                }
                else
                {
                    float t = Mathf.Clamp01((y - 2) / (float)(size - 5));
                    Color grad = Lerp(bottom, top, t);
                    if (y >= size - 4) grad = Lerp(grad, Color.white, 0.30f);   // top bevel
                    else if (y == size - 5) grad = Lerp(grad, Color.white, 0.15f);
                    if (y <= 3) grad = Lerp(grad, Color.black, 0.25f);          // bottom shadow
                    c = ToC32(grad);
                }
                px[y * size + x] = c;
            }
        }
        return WriteSprite(name, size, size, px, new Vector4(6, 6, 6, 6));
    }

    /// <summary>
    /// 128×16 horizontal red→yellow→blue tuning bar (HANDLING/ENGINE/GRIP,
    /// research-log 6.6) with a dark 1 px frame, top highlight and bottom
    /// shadow. 9-slice border keeps the dark ends when stretched.
    /// </summary>
    private static Sprite BuildSliderTrack(MenuTheme theme)
    {
        const int w = 128, h = 16;
        Color32[] px = new Color32[w * h];
        Color32 frame = ToC32(theme.PlateDark);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                Color c = t < 0.5f
                    ? Lerp(theme.SliderRed, theme.SliderYellow, t * 2f)
                    : Lerp(theme.SliderYellow, theme.SliderBlue, (t - 0.5f) * 2f);
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1)
                {
                    px[y * w + x] = frame;
                }
                else if (y == h - 2)
                {
                    px[y * w + x] = ToC32(Lerp(c, Color.white, 0.35f));  // top highlight
                }
                else if (y == 1)
                {
                    px[y * w + x] = ToC32(Lerp(c, Color.black, 0.30f));  // bottom shadow
                }
                else
                {
                    px[y * w + x] = ToC32(c);
                }
            }
        }
        return WriteSprite("Slider_Track", w, h, px, new Vector4(0, 3, 0, 3));
    }

    /// <summary>20×28 yellow slider marker with a dark outline (menu-style.md
    /// Screen 2 "yellow marker"). Simple sprite — never sliced.</summary>
    private static Sprite BuildSliderMarker(MenuTheme theme)
    {
        const int w = 20, h = 28;
        Color32[] px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool border = x < 2 || y < 2 || x >= w - 2 || y >= h - 2;
                Color c;
                if (border) c = theme.PlateDark;
                else if (y >= h - 4) c = Lerp(theme.SliderYellow, Color.white, 0.4f);
                else c = theme.SliderYellow;
                px[y * w + x] = ToC32(c);
            }
        }
        return WriteSprite("Slider_Marker", w, h, px, Vector4.zero);
    }

    /// <summary>
    /// 64×64 black watercraft thumbnail tile with a `borderPx`-wide frame
    /// (white for unselected, green for selected — menu-style.md Screen 2).
    /// 9-slice border 4 px keeps the frame and corners crisp at any tile size.
    /// </summary>
    private static Sprite BuildTileFrame(MenuTheme theme, string name, Color borderColor, int borderPx)
    {
        const int size = 64;
        Color32[] px = new Color32[size * size];
        Color32 black = new Color32(16, 16, 19, 255);          // "4 black tiles"
        Color32 innerDark = ToC32(Lerp(theme.PlateDark, Color.black, 0.5f));
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int edge = Mathf.Min(x, Mathf.Min(y, Mathf.Min(size - 1 - x, size - 1 - y)));
                Color32 c;
                if (edge < borderPx) c = ToC32(borderColor);
                else if (edge == borderPx) c = innerDark;
                else c = black;
                px[y * size + x] = c;
            }
        }
        return WriteSprite(name, size, size, px, new Vector4(4, 4, 4, 4));
    }

    /// <summary>32×2 subtle dark-teal row separator (menu-style.md Screen 3
    /// "Row separators are subtle dark-teal lines").</summary>
    private static void BuildSeparator(MenuTheme theme)
    {
        const int w = 32, h = 2;
        Color32[] px = new Color32[w * h];
        Color32 line = ToC32(Lerp(theme.PlateDark, Color.black, 0.35f));
        for (int i = 0; i < px.Length; i++) px[i] = line;
        WriteSprite("Separator_Line", w, h, px, Vector4.zero);
    }

    /// <summary>
    /// 128×128 mottled purple submenu backdrop (menu-style.md "Submenu
    /// backdrop"): two octaves of deterministic value noise around
    /// BackdropPurple. Simple sprite — tiled/stretched full-screen by 6.7.
    /// </summary>
    private static void BuildMottle(MenuTheme theme)
    {
        const int size = 128;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float n = 0.65f * ValueNoise(x / 24f, y / 24f)
                        + 0.35f * ValueNoise(x / 9f, y / 9f);
                Color c = theme.BackdropPurple * (0.8f + 0.4f * n);
                px[y * size + x] = ToC32(c);
            }
        }
        WriteSprite("Backdrop_Mottle", size, size, px, Vector4.zero);
    }

    // ---------------------------------------------------------------- theme

    private static MenuTheme LoadOrCreateTheme()
    {
        MenuTheme theme = AssetDatabase.LoadAssetAtPath<MenuTheme>(ThemePath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<MenuTheme>();
            AssetDatabase.CreateAsset(theme, ThemePath);
        }
        return theme;
    }

    // ---------------------------------------------------------------- prefabs

    /// <summary>Main-menu entry bar: green gradient plate + bold uppercase
    /// label (6.7 tints the label lime when selected).</summary>
    private static void BuildMenuEntryPrefab(MenuTheme theme, Sprite plate)
    {
        GameObject root = MakeRoot("MenuEntry", new Vector2(360, 56));
        Image img = root.AddComponent<Image>();
        img.sprite = plate;
        img.type = Image.Type.Sliced;
        img.color = Color.white;

        AddStretchedText(root.transform, "Label", "MENU ENTRY", 30,
            theme.BorderWhite, TextAnchor.MiddleCenter, 8);
        SavePrefab(root, "MenuEntry");
    }

    /// <summary>Green title plate with a left title and right-aligned
    /// "(A) ENTER / (B) GO BACK" hints (spec "Visible controller hints").</summary>
    private static void BuildTitleBarPrefab(MenuTheme theme, Sprite plate)
    {
        GameObject root = MakeRoot("TitleBar", new Vector2(720, 72));
        Image img = root.AddComponent<Image>();
        img.sprite = plate;
        img.type = Image.Type.Sliced;
        img.color = Color.white;

        Color dim = Lerp(theme.BorderWhite, Color.black, 0.30f);
        AddAnchoredText(root.transform, "Title", "TITLE", 36, theme.BorderWhite,
            TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(20, 0), new Vector2(420, 48));
        AddAnchoredText(root.transform, "Hints", "(A) ENTER    (B) GO BACK", 20, dim,
            TextAnchor.MiddleRight, new Vector2(1f, 0.5f), new Vector2(-20, 0), new Vector2(320, 32));
        SavePrefab(root, "TitleBar");
    }

    /// <summary>One tuning row: setting label, red→yellow→blue track, yellow
    /// marker and MIN/MAX end tags (6.7 moves the marker and fills the tags
    /// with LIGHT↔HEAVY, DASH↔TOP END, LOOSE↔TIGHT).</summary>
    private static void BuildTuningSliderPrefab(MenuTheme theme, Sprite track, Sprite marker)
    {
        GameObject root = MakeRoot("TuningSlider", new Vector2(360, 64));
        Color dim = Lerp(theme.BorderWhite, Color.black, 0.30f);

        AddAnchoredText(root.transform, "Label", "SETTING", 20, theme.BorderWhite,
            TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0, -12), new Vector2(340, 22));

        GameObject trackGo = new GameObject("Track", typeof(RectTransform));
        trackGo.transform.SetParent(root.transform, false);
        RectTransform trackRt = trackGo.GetComponent<RectTransform>();
        trackRt.anchorMin = trackRt.anchorMax = new Vector2(0.5f, 0.5f);
        trackRt.sizeDelta = new Vector2(320, 14);
        trackRt.anchoredPosition = new Vector2(0, -8);
        Image trackImg = trackGo.AddComponent<Image>();
        trackImg.sprite = track;
        trackImg.type = Image.Type.Sliced;
        trackImg.color = Color.white;

        GameObject markerGo = new GameObject("Marker", typeof(RectTransform));
        markerGo.transform.SetParent(root.transform, false);
        RectTransform markerRt = markerGo.GetComponent<RectTransform>();
        markerRt.anchorMin = markerRt.anchorMax = new Vector2(0.5f, 0.5f);
        markerRt.sizeDelta = new Vector2(18, 26);
        markerRt.anchoredPosition = new Vector2(0, -8); // 6.7 slides x between -160..160
        Image markerImg = markerGo.AddComponent<Image>();
        markerImg.sprite = marker;
        markerImg.type = Image.Type.Simple;
        markerImg.color = Color.white;

        AddAnchoredText(root.transform, "MinTag", "MIN", 14, dim,
            TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(24, -26), new Vector2(120, 16));
        AddAnchoredText(root.transform, "MaxTag", "MAX", 14, dim,
            TextAnchor.MiddleRight, new Vector2(1f, 0.5f), new Vector2(-24, -26), new Vector2(120, 16));
        SavePrefab(root, "TuningSlider");
    }

    /// <summary>Watercraft thumbnail tile: black frame, hidden selected-frame
    /// overlay and "1P" badge that 6.7 activates together on selection.</summary>
    private static void BuildThumbnailTilePrefab(MenuTheme theme, Sprite frame, Sprite frameSelected)
    {
        GameObject root = MakeRoot("ThumbnailTile", new Vector2(96, 96));
        Image img = root.AddComponent<Image>();
        img.sprite = frame;
        img.type = Image.Type.Sliced;
        img.color = Color.white;

        GameObject selGo = new GameObject("SelectedFrame", typeof(RectTransform));
        selGo.transform.SetParent(root.transform, false);
        RectTransform selRt = selGo.GetComponent<RectTransform>();
        selRt.anchorMin = Vector2.zero;
        selRt.anchorMax = Vector2.one;
        selRt.offsetMin = selRt.offsetMax = Vector2.zero;
        Image selImg = selGo.AddComponent<Image>();
        selImg.sprite = frameSelected;
        selImg.type = Image.Type.Sliced;
        selImg.color = Color.white;
        selGo.SetActive(false);

        AddAnchoredText(root.transform, "Badge1P", "1P", 18, theme.AccentLime,
            TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(6, -6), new Vector2(60, 22));
        root.transform.Find("Badge1P").gameObject.SetActive(false);
        SavePrefab(root, "ThumbnailTile");
    }

    /// <summary>One Circuit Ranking row: rank number, craft thumbnail, rider
    /// name and small lime "POINTS n" value underneath (menu-style.md
    /// Screen 3; 6.7 tints 1st place green).</summary>
    private static void BuildRankingRowPrefab(MenuTheme theme, Sprite frame)
    {
        GameObject root = MakeRoot("RankingRow", new Vector2(560, 72));

        AddAnchoredText(root.transform, "Rank", "1", 32, theme.BorderWhite,
            TextAnchor.MiddleCenter, new Vector2(0f, 0.5f), new Vector2(24, 0), new Vector2(40, 40));

        GameObject thumbGo = new GameObject("Thumb", typeof(RectTransform));
        thumbGo.transform.SetParent(root.transform, false);
        RectTransform thumbRt = thumbGo.GetComponent<RectTransform>();
        thumbRt.anchorMin = thumbRt.anchorMax = new Vector2(0f, 0.5f);
        thumbRt.sizeDelta = new Vector2(48, 48);
        thumbRt.anchoredPosition = new Vector2(72, 0);
        Image thumbImg = thumbGo.AddComponent<Image>();
        thumbImg.sprite = frame;
        thumbImg.type = Image.Type.Sliced;
        thumbImg.color = Color.white;

        AddAnchoredText(root.transform, "Name", "RIDER", 26, theme.BorderWhite,
            TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(110, 10), new Vector2(320, 28));
        AddAnchoredText(root.transform, "Points", "POINTS 0", 16, theme.AccentLime,
            TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(110, -16), new Vector2(320, 20));
        SavePrefab(root, "RankingRow");
    }

    // -------------------------------------------------------------- helpers

    private static GameObject MakeRoot(string name, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        return go;
    }

    private static void AddStretchedText(Transform parent, string name, string text,
        int fontSize, Color color, TextAnchor align, float margin)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(margin, margin);
        rt.offsetMax = new Vector2(-margin, -margin);
        FillText(go, text, fontSize, color, align);
    }

    private static void AddAnchoredText(Transform parent, string name, string text,
        int fontSize, Color color, TextAnchor align, Vector2 anchor,
        Vector2 anchoredPosition, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = anchoredPosition;
        FillText(go, text, fontSize, color, align);
    }

    /// <summary>Bold built-in font, uppercase English (design.md §10: fonts
    /// are built-in; bold is synthesized — assumptions-log 6.6).</summary>
    private static void FillText(GameObject go, string text, int fontSize, Color color, TextAnchor align)
    {
        Text t = go.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontStyle = FontStyle.Bold;
        t.text = text;
        t.fontSize = fontSize;
        t.color = color;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
    }

    private static void SavePrefab(GameObject root, string name)
    {
        string path = PrefabFolder + "/" + name + ".prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
        {
            AssetDatabase.DeleteAsset(path);
        }
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
    }

    /// <summary>
    /// Writes one sprite: PNG on disk (plain texture import) + `.asset` sprite
    /// with the 9-slice border baked in, so Image.type = Sliced keeps borders
    /// and corners crisp at any stretched size.
    /// </summary>
    private static Sprite WriteSprite(string name, int w, int h, Color32[] pixels, Vector4 border)
    {
        string pngPath = SpriteFolder + "/" + name + ".png";
        string spritePath = SpriteFolder + "/" + name + ".asset";

        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply();
        File.WriteAllBytes(pngPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        TextureImporter importer = AssetImporter.GetAtPath(pngPath) as TextureImporter;
        if (importer == null)
        {
            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
            importer = AssetImporter.GetAtPath(pngPath) as TextureImporter;
        }
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            // Unity 6 defaults new textures to nPOTScale=ToNearest2, which
            // resized the 20×28 marker to 16×32 and broke Sprite.Create; keep
            // the exact generated dimensions.
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }

        Texture2D texAsset = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
        Sprite sprite = Sprite.Create(texAsset, new Rect(0, 0, w, h),
            new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect, border);
        if (AssetDatabase.LoadAssetAtPath<Sprite>(spritePath) != null)
        {
            AssetDatabase.DeleteAsset(spritePath);
        }
        AssetDatabase.CreateAsset(sprite, spritePath);
        return AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
    }

    private static void EnsureFolder(string parent, string name)
    {
        string path = parent + "/" + name;
        if (!AssetDatabase.IsValidFolder(path))
        {
            AssetDatabase.CreateFolder(parent, name);
        }
    }

    // --- tiny color math (kept local so the factory stays dependency-free) ---

    private static Color Lerp(Color a, Color b, float t)
    {
        return Color.Lerp(a, b, Mathf.Clamp01(t));
    }

    private static Color Brighten(Color c, float factor)
    {
        return new Color(
            Mathf.Min(1f, c.r * factor),
            Mathf.Min(1f, c.g * factor),
            Mathf.Min(1f, c.b * factor),
            c.a);
    }

    private static Color32 ToC32(Color c)
    {
        return new Color32(
            (byte)(Mathf.Clamp01(c.r) * 255f),
            (byte)(Mathf.Clamp01(c.g) * 255f),
            (byte)(Mathf.Clamp01(c.b) * 255f),
            (byte)(Mathf.Clamp01(c.a) * 255f));
    }

    private static float Smooth(float t)
    {
        return t * t * (3f - 2f * t);
    }

    private static float Hash01(int x, int y)
    {
        int h = x * 734287 + y * 357219;
        h ^= h >> 13;
        h *= 1274126177;
        h ^= h >> 16;
        return (h & 0xFFFF) / 65535f;
    }

    private static float ValueNoise(float fx, float fy)
    {
        int x0 = Mathf.FloorToInt(fx);
        int y0 = Mathf.FloorToInt(fy);
        float tx = Smooth(fx - x0);
        float ty = Smooth(fy - y0);
        float a = Hash01(x0, y0);
        float b = Hash01(x0 + 1, y0);
        float c = Hash01(x0, y0 + 1);
        float d = Hash01(x0 + 1, y0 + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }
}