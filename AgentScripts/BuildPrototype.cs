using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Tilemaps;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class PrototypeSceneBuilder
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";

    public static string Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            return "Refused to build: active scene is " + scene.path;

        GameObject oldRoot = GameObject.Find("Alternative Controller Prototype");
        if (oldRoot != null) Object.DestroyImmediate(oldRoot);

        Camera camera = Camera.main;
        if (camera == null) camera = Object.FindAnyObjectByType<Camera>();
        if (camera == null)
        {
            GameObject cameraObject = new GameObject("Main Camera");
            camera = cameraObject.AddComponent<Camera>();
            cameraObject.tag = "MainCamera";
        }
        camera.orthographic = true;
        camera.orthographicSize = 4.5f;
        camera.transform.position = new Vector3(0f, 0f, -10f);
        camera.transform.rotation = Quaternion.identity;

        Transform root = new GameObject("Alternative Controller Prototype").transform;
        EnsureAssetFolder("Assets/PrototypeTiles");
        EnsureAssetFolder("Assets/TilePalettes");

        Sprite backgroundSprite = LoadSprite("Assets/Images/Backgrounds/backgroundColorGrass.png");
        GameObject background = Child(root, "Level Background");
        SpriteRenderer backgroundRenderer = background.AddComponent<SpriteRenderer>();
        backgroundRenderer.sprite = backgroundSprite;
        backgroundRenderer.sortingOrder = -20;
        backgroundRenderer.drawMode = SpriteDrawMode.Tiled;
        backgroundRenderer.size = new Vector2(16.5f, 9.2f);
        background.transform.localPosition = new Vector3(0f, 0f, 5f);

        int grassPngCount;
        Tile[] grassPaletteTiles = LoadAllGrassTiles(out grassPngCount);
        Tile grassLeftTile = grassPaletteTiles.First(tile => tile.name == "slice01_01");
        Tile grassMidTile = grassPaletteTiles.First(tile => tile.name == "slice02_02");
        Tile grassRightTile = grassPaletteTiles.First(tile => tile.name == "slice03_03");

        Sprite[] blockSprites =
        {
            LoadSprite("Assets/Images/Blocks/PNG/element_green_square.png"),
            LoadSprite("Assets/Images/Blocks/PNG/element_yellow_square.png"),
            LoadSprite("Assets/Images/Blocks/PNG/element_purple_square.png"),
            LoadSprite("Assets/Images/Blocks/PNG/element_blue_square.png"),
            LoadSprite("Assets/Images/Blocks/PNG/element_red_square.png"),
            LoadSprite("Assets/Images/Blocks/PNG/element_green_square_glossy.png"),
            LoadSprite("Assets/Images/Blocks/PNG/element_grey_square.png")
        };
        string[] blockTileNames = { "Tetris I Green", "Tetris O Yellow", "Tetris T Purple", "Tetris J Blue", "Tetris L Red", "Tetris S Mint", "Tetris Z Grey" };
        Tile[] blockTiles = new Tile[blockSprites.Length];
        for (int i = 0; i < blockSprites.Length; i++)
        {
            blockTiles[i] = GetOrCreateTile("Assets/PrototypeTiles/" + blockTileNames[i].Replace(" ", string.Empty) + ".asset", blockTileNames[i], blockSprites[i], Tile.ColliderType.Grid);
            blockTiles[i].transform = Matrix4x4.Scale(Vector3.one * (0.7f / blockSprites[i].bounds.size.x));
            EditorUtility.SetDirty(blockTiles[i]);
        }

        PhysicsMaterial2D movementMaterial = GetOrCreateMovementMaterial();
        BuildGrassTilemap(root, grassLeftTile, grassMidTile, grassRightTile, movementMaterial);
        BuildBlockTilemap(root, movementMaterial);
        BuildPalette("Assets/TilePalettes/Grass Palette.prefab", "Grass Palette", grassPaletteTiles, new Vector3(0.7f, 0.7f, 1f), 8);
        BuildPalette("Assets/TilePalettes/Tetris Palette.prefab", "Tetris Palette", blockTiles, new Vector3(0.7f, 0.7f, 1f), 7);
        DeleteNonSquareTileAssets();

        GameObject player = Child(root, "Player");
        player.transform.localPosition = new Vector3(-3.12f, -2.13f, 0f);
        Rigidbody2D body = player.AddComponent<Rigidbody2D>();
        body.gravityScale = 3f;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        CapsuleCollider2D playerCollider = player.AddComponent<CapsuleCollider2D>();
        playerCollider.size = new Vector2(0.5f, 0.84f);
        playerCollider.direction = CapsuleDirection2D.Vertical;
        playerCollider.sharedMaterial = movementMaterial;
        Sprite idle = LoadSprite("Assets/Images/Character/alienPink.png");
        Sprite walkOne = LoadSprite("Assets/Images/Character/alienPink_walk1.png");
        Sprite walkTwo = LoadSprite("Assets/Images/Character/alienPink_walk2.png");
        GameObject characterVisual = Child(player.transform, "Character Sprite");
        SpriteRenderer characterRenderer = characterVisual.AddComponent<SpriteRenderer>();
        characterRenderer.sprite = idle;
        characterRenderer.sortingOrder = 10;
        characterVisual.transform.localPosition = -idle.bounds.center;

        Canvas canvas = BuildCanvas(root);
        BuildShapeLegend(canvas.transform, blockSprites);
        Text status = BuildText(canvas.transform, "Instructions", 27, TextAnchor.UpperCenter,
            new Vector2(0.04f, 0.66f), new Vector2(0.96f, 0.81f), new Vector2(0f, -8f));
        Text result = BuildText(canvas.transform, "Level Complete", 76, TextAnchor.MiddleCenter,
            new Vector2(0.04f, 0.37f), new Vector2(0.96f, 0.63f), Vector2.zero);
        result.enabled = false;

        AlternativeControllerPrototype game = player.AddComponent<AlternativeControllerPrototype>();
        game.playerBody = body;
        game.characterSprite = characterRenderer;
        game.idleSprite = idle;
        game.walkSpriteOne = walkOne;
        game.walkSpriteTwo = walkTwo;
        game.blockSprites = blockSprites;
        game.blockMaterial = movementMaterial;
        game.statusText = status;
        game.resultText = result;
        game.gameCamera = camera;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "Built the one-screen alternative controller level in " + scene.path + ". Grass Palette contains " + grassPaletteTiles.Length + " grass tiles from " + grassPngCount + " PNG files.";
    }

    private static Sprite LoadSprite(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().FirstOrDefault();
    }

    private static void EnsureAssetFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        string folderName = Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent)) EnsureAssetFolder(parent);
        AssetDatabase.CreateFolder(parent, folderName);
    }

    private static GameObject Child(Transform parent, string name)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    private static Tile GetOrCreateTile(string path, string tileName, Sprite sprite, Tile.ColliderType colliderType)
    {
        Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
        if (tile == null)
        {
            tile = ScriptableObject.CreateInstance<Tile>();
            tile.name = tileName;
            AssetDatabase.CreateAsset(tile, path);
        }
        tile.sprite = sprite;
        tile.colliderType = colliderType;
        tile.flags = TileFlags.None;
        EditorUtility.SetDirty(tile);
        return tile;
    }

    private static Tile[] LoadAllGrassTiles(out int pngCount)
    {
        string[] files = Directory.GetFiles("Assets/Images/PNG Grass", "*.png", SearchOption.AllDirectories)
            .OrderBy(path => path, System.StringComparer.OrdinalIgnoreCase).ToArray();
        var tiles = new System.Collections.Generic.List<Tile>();
        pngCount = files.Length;

        foreach (string file in files)
        {
            string assetPath = file.Replace('\\', '/');
            string fileName = Path.GetFileNameWithoutExtension(assetPath);
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<Sprite>()
                .OrderBy(sprite => sprite.name, System.StringComparer.OrdinalIgnoreCase).ToArray();

            foreach (Sprite sprite in sprites)
            {
                if (Mathf.Abs(sprite.rect.width - sprite.rect.height) > 0.01f) continue;
                string tileName = sprites.Length == 1 ? fileName : fileName + "_" + sprite.name;
                tileName = SanitizeAssetName(tileName);
                Tile tile = GetOrCreateTile("Assets/PrototypeTiles/" + tileName + ".asset", tileName, sprite, Tile.ColliderType.Grid);

                if (!tiles.Contains(tile)) tiles.Add(tile);
            }
        }

        return tiles.ToArray();
    }

    private static void DeleteNonSquareTileAssets()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Tile", new[] { "Assets/PrototypeTiles" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
            if (tile != null && tile.sprite != null && Mathf.Abs(tile.sprite.rect.width - tile.sprite.rect.height) > 0.01f)
                AssetDatabase.DeleteAsset(path);
        }
    }

    private static string SanitizeAssetName(string value)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '_');
        return value.Replace(' ', '_');
    }

    private static PhysicsMaterial2D GetOrCreateMovementMaterial()
    {
        const string path = "Assets/PrototypeTiles/LowFriction.physicsMaterial2D";
        PhysicsMaterial2D material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(path);
        if (material == null)
        {
            material = new PhysicsMaterial2D("Low Friction") { friction = 0f, bounciness = 0f };
            AssetDatabase.CreateAsset(material, path);
        }
        material.friction = 0f;
        material.bounciness = 0f;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void BuildGrassTilemap(Transform parent, Tile left, Tile middle, Tile right, PhysicsMaterial2D movementMaterial)
    {
        GameObject gridObject = Child(parent, "Grass Grid");
        Grid grid = gridObject.AddComponent<Grid>();
        grid.cellSize = new Vector3(0.7f, 0.7f, 1f);
        gridObject.transform.localPosition = new Vector3(-3.6f, -3.25f, 0f);

        GameObject mapObject = new GameObject("Ground Tilemap");
        mapObject.transform.SetParent(gridObject.transform, false);
        Tilemap map = mapObject.AddComponent<Tilemap>();
        TilemapRenderer renderer = mapObject.AddComponent<TilemapRenderer>();
        renderer.sortingOrder = 0;
        Rigidbody2D body = mapObject.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Static;
        TilemapCollider2D collider = mapObject.AddComponent<TilemapCollider2D>();
        collider.maximumTileChangeCount = 1000;
        collider.sharedMaterial = movementMaterial;

        map.SetTile(new Vector3Int(0, 0, 0), left);
        map.SetTile(new Vector3Int(1, 0, 0), middle);
        map.SetTile(new Vector3Int(2, 0, 0), middle);
        map.SetTile(new Vector3Int(3, 0, 0), right);
        map.SetTile(new Vector3Int(7, 0, 0), left);
        map.SetTile(new Vector3Int(8, 0, 0), middle);
        map.SetTile(new Vector3Int(9, 0, 0), right);
        map.CompressBounds();
    }

    private static void BuildBlockTilemap(Transform parent, PhysicsMaterial2D movementMaterial)
    {
        GameObject gridObject = Child(parent, "Block Grid");
        Grid grid = gridObject.AddComponent<Grid>();
        grid.cellSize = new Vector3(0.7f, 0.7f, 1f);
        gridObject.transform.localPosition = new Vector3(-3.85f, -3.25f, 0f);

        GameObject mapObject = new GameObject("Block Tilemap");
        mapObject.transform.SetParent(gridObject.transform, false);
        mapObject.AddComponent<Tilemap>();
        TilemapRenderer renderer = mapObject.AddComponent<TilemapRenderer>();
        renderer.sortingOrder = 2;
        Rigidbody2D body = mapObject.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Static;
        TilemapCollider2D collider = mapObject.AddComponent<TilemapCollider2D>();
        collider.sharedMaterial = movementMaterial;
    }

    private static void BuildPalette(string prefabPath, string paletteName, Tile[] tiles, Vector3 cellSize, int columns)
    {
        GameObject palette = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (palette == null)
            palette = GridPaletteUtility.CreateNewPalette("Assets/TilePalettes", paletteName,
                GridLayout.CellLayout.Rectangle, GridPalette.CellSizing.Manual, cellSize, GridLayout.CellSwizzle.XYZ);
        if (palette == null) return;

        GameObject paletteContents = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            Grid grid = paletteContents.GetComponent<Grid>();
            if (grid != null) grid.cellSize = cellSize;
            Tilemap map = paletteContents.GetComponentInChildren<Tilemap>();
            if (map == null) return;
            map.ClearAllTiles();
            for (int i = 0; i < tiles.Length; i++)
                map.SetTile(new Vector3Int(i % columns, i / columns, 0), tiles[i]);
            PrefabUtility.SaveAsPrefabAsset(paletteContents, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(paletteContents);
        }
    }

    private static Canvas BuildCanvas(Transform parent)
    {
        GameObject canvasObject = Child(parent, "Prototype HUD");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasObject.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    private static void BuildShapeLegend(Transform parent, Sprite[] sprites)
    {
        Vector2Int[][] shapes =
        {
            new[] { new Vector2Int(-2, 0), new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0) },
            new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(-1, 1), new Vector2Int(0, 1) },
            new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1) },
            new[] { new Vector2Int(-1, 1), new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0) },
            new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(1, 1) },
            new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(1, 1) },
            new[] { new Vector2Int(-1, 1), new Vector2Int(0, 1), new Vector2Int(0, 0), new Vector2Int(1, 0) }
        };

        GameObject panel = new GameObject("Block Selection Legend", typeof(RectTransform));
        panel.transform.SetParent(parent, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.04f, 0.82f);
        panelRect.anchorMax = new Vector2(0.96f, 0.99f);
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;

        const float iconCellSize = 18f;
        for (int i = 0; i < shapes.Length; i++)
        {
            GameObject item = new GameObject("Block Preview " + (i + 1), typeof(RectTransform));
            item.transform.SetParent(panel.transform, false);
            RectTransform itemRect = item.GetComponent<RectTransform>();
            itemRect.anchorMin = new Vector2(i / 7f, 0f);
            itemRect.anchorMax = new Vector2((i + 1) / 7f, 1f);
            itemRect.offsetMin = Vector2.zero;
            itemRect.offsetMax = Vector2.zero;

            int minX = shapes[i].Min(cell => cell.x);
            int maxX = shapes[i].Max(cell => cell.x);
            int minY = shapes[i].Min(cell => cell.y);
            int maxY = shapes[i].Max(cell => cell.y);
            foreach (Vector2Int cell in shapes[i])
            {
                GameObject icon = new GameObject("Tile Preview", typeof(RectTransform));
                icon.transform.SetParent(item.transform, false);
                RectTransform iconRect = icon.GetComponent<RectTransform>();
                iconRect.sizeDelta = new Vector2(iconCellSize, iconCellSize);
                iconRect.anchoredPosition = new Vector2(
                    (cell.x - (minX + maxX) * 0.5f) * iconCellSize,
                    (cell.y - (minY + maxY) * 0.5f) * iconCellSize + 20f);
                Image image = icon.AddComponent<Image>();
                image.sprite = sprites[i];
                image.preserveAspect = true;
                image.raycastTarget = false;
            }

            Text number = BuildText(item.transform, "Number", 27, TextAnchor.LowerCenter,
                new Vector2(0f, 0f), new Vector2(1f, 0.30f), Vector2.zero);
            number.text = (i + 1).ToString();
        }
    }

    private static Text BuildText(Transform parent, string name, int fontSize, TextAnchor anchor,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.anchoredPosition = anchoredPosition;
        Text text = textObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = FontStyle.Bold;
        text.alignment = anchor;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = string.Empty;
        Outline outline = textObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.08f, 0.12f, 0.16f, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);
        return text;
    }
}
