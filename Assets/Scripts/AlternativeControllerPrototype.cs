using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

/// <summary>
/// One-screen keyboard prototype: guide a falling Tetris piece into the gap,
/// then use the resulting bridge to reach the far platform.
/// </summary>
public sealed class AlternativeControllerPrototype : MonoBehaviour
{
    public Rigidbody2D playerBody;
    public SpriteRenderer characterSprite;
    public Sprite idleSprite;
    public Sprite walkSpriteOne;
    public Sprite walkSpriteTwo;
    public Sprite[] blockSprites;
    public PhysicsMaterial2D blockMaterial;
    public Text statusText;
    public Text resultText;
    public Camera gameCamera;
    public Tilemap goalTilemap;

    public float playerSpeed = 3.3f;
    public float jumpSpeed = 7.2f;
    public float blockSpeed = 3.5f;
    public float blockDropSpeed = 4.5f;
    public float blockFallSpeed = 2.6f;
    public float landingLeeway = 0.35f;
    private enum ControlMode { Entering, Player, FallingPiece, LevelSelect }

    private static readonly Vector2Int[][] Shapes =
    {
        new[] { new Vector2Int(-2, 0), new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0) },
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(-1, 1), new Vector2Int(0, 1) },
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1) },
        new[] { new Vector2Int(-1, 1), new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0) },
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(1, 1) },
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(1, 1) },
        new[] { new Vector2Int(-1, 1), new Vector2Int(0, 1), new Vector2Int(0, 0), new Vector2Int(1, 0) }
    };

    private const float CellSize = 0.7f;
    private const float EntryExtraWalkIn = 0.5f;
    private ControlMode mode;
    private ControlMode modeBeforeLevelSelect;
    private PrototypeFallingPiece activePiece;
    private int activeShape = -1;
    private int activeReaderIndex = -1;
    private PrototypeFallingPiece keyboardPiece;
    private int keyboardShape = -1;
    private int keyboardSelectionOrder;
    private readonly PrototypeFallingPiece[] readerPieces = new PrototypeFallingPiece[3];
    private readonly int[] readerShapes = { -1, -1, -1 };
    private readonly int[] readerSelectionOrder = { 0, 0, 0 };
    private int selectionOrder;
    private Vector2 playerSpawn;
    private float entryTargetX;
    private bool playerWasSimulatedBeforeMenu;
    private readonly PrototypeFallingPiece[] piecesBeforeMenu = new PrototypeFallingPiece[4];
    private readonly bool[] pieceSimulationBeforeMenu = new bool[4];
    private readonly Vector2[] pieceVelocityBeforeMenu = new Vector2[4];
    private bool levelComplete;
    private bool grounded;
    private float walkTimer;
    private bool useSecondWalkFrame;

    private void Start()
    {
        if (gameCamera == null) gameCamera = Camera.main;
        if (goalTilemap == null && transform.parent != null)
        {
            Transform goal = transform.parent.Find("Grass Grid/Goal Tilemap");
            if (goal != null) goalTilemap = goal.GetComponent<Tilemap>();
        }
        playerSpawn = playerBody.position;
        SetCharacterSprite(idleSprite);
        if (resultText != null) resultText.enabled = false;
        BeginLevelEntry();
    }

    private void Update()
    {
        if (Keyboard.current == null || playerBody == null) return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame && mode != ControlMode.LevelSelect)
        {
            OpenLevelSelector(false);
            return;
        }

        if (mode == ControlMode.LevelSelect)
        {
            if (!levelComplete && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                CloseLevelSelector();
                return;
            }

            int selectedLevel = ReadLevelKey();
            if (selectedLevel >= 0) LoadLevel(selectedLevel);
            return;
        }

        RemoveNonActivePiecesAtScreenEdges();

        if (mode == ControlMode.Entering)
        {
            AnimatePlayer(Mathf.Sign(entryTargetX - playerBody.position.x));
            return;
        }

        int pressedShape = ReadShapeKey();
        if (pressedShape >= 0)
        {
            if (activePiece != null && pressedShape == activeShape)
            {
                RemoveActivePiece();
                return;
            }

            SpawnPiece(pressedShape);
            return;
        }

        if (mode == ControlMode.FallingPiece)
        {
            bool rotated = Keyboard.current.rKey.wasPressedThisFrame && activePiece != null && activePiece.TryRotate();
            SteerPiece();
            if (Keyboard.current.rKey.wasPressedThisFrame)
                SetStatus(rotated ? "BLOCK ROTATED — continue steering with WASD" :
                    "ROTATION BLOCKED — the block would overlap a collider");
            if (activePiece != null && activePiece.TouchesScreenEdge(gameCamera))
                RemoveActivePiece();
            return;
        }

        UpdatePlayer();
    }

    private void FixedUpdate()
    {
        if ((mode == ControlMode.Entering || mode == ControlMode.Player) && playerBody != null &&
            playerBody.position.y < gameCamera.transform.position.y - gameCamera.orthographicSize - 0.45f)
        {
            RestartLevel();
            return;
        }

        if (mode == ControlMode.Entering && playerBody != null)
        {
            float direction = Mathf.Sign(entryTargetX - playerBody.position.x);
            Vector2 velocity = playerBody.linearVelocity;
            velocity.x = direction * playerSpeed;
            playerBody.linearVelocity = velocity;
            if (Mathf.Abs(entryTargetX - playerBody.position.x) <= 0.06f)
            {
                Vector2 position = playerBody.position;
                position.x = entryTargetX;
                playerBody.position = position;
                velocity = playerBody.linearVelocity;
                velocity.x = 0f;
                playerBody.linearVelocity = velocity;
                mode = ControlMode.Player;
                SetCharacterSprite(idleSprite);
                SetStatus(PlayerInstructions());
            }
            return;
        }
    }

    private void UpdatePlayer()
    {
        Keyboard keyboard = Keyboard.current;
        float horizontal = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        Vector2 velocity = playerBody.linearVelocity;
        velocity.x = horizontal * playerSpeed;

        if (keyboard.wKey.wasPressedThisFrame && grounded)
        {
            velocity.y = jumpSpeed;
            grounded = false;
        }
        else if (keyboard.sKey.isPressed && velocity.y < 0f)
        {
            velocity.y = Mathf.Max(velocity.y, -9f);
        }

        playerBody.linearVelocity = velocity;
        AnimatePlayer(horizontal);

        float halfWidth = gameCamera.orthographicSize * gameCamera.aspect;
        Vector2 position = playerBody.position;
        position.x = Mathf.Clamp(position.x, gameCamera.transform.position.x - halfWidth + 0.25f,
            gameCamera.transform.position.x + halfWidth - 0.25f);
        playerBody.position = position;

        if (activePiece != null && activePiece.IsLanded)
        {
            SetStatus("BRIDGE READY — A/D to cross\nRFID tags can hold 3 blocks total");
        }
        else if (activePiece == null)
        {
            SetStatus(PlayerInstructions());
        }
    }

    private void AnimatePlayer(float horizontal)
    {
        if (Mathf.Abs(horizontal) < 0.01f)
        {
            walkTimer = 0f;
            SetCharacterSprite(idleSprite);
            characterSprite.flipX = false;
            return;
        }

        characterSprite.flipX = horizontal < 0f;
        walkTimer += Time.deltaTime;
        if (walkTimer >= 0.16f)
        {
            walkTimer = 0f;
            useSecondWalkFrame = !useSecondWalkFrame;
        }
        SetCharacterSprite(useSecondWalkFrame ? walkSpriteTwo : walkSpriteOne);
    }

    private void SetCharacterSprite(Sprite sprite)
    {
        if (characterSprite == null || sprite == null) return;
        if (characterSprite.sprite != sprite) characterSprite.sprite = sprite;
        characterSprite.transform.localPosition = -sprite.bounds.center;
    }

    private int ReadShapeKey()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) return 0;
        if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) return 1;
        if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame) return 2;
        if (keyboard.digit4Key.wasPressedThisFrame || keyboard.numpad4Key.wasPressedThisFrame) return 3;
        if (keyboard.digit5Key.wasPressedThisFrame || keyboard.numpad5Key.wasPressedThisFrame) return 4;
        if (keyboard.digit6Key.wasPressedThisFrame || keyboard.numpad6Key.wasPressedThisFrame) return 5;
        if (keyboard.digit7Key.wasPressedThisFrame || keyboard.numpad7Key.wasPressedThisFrame) return 6;
        return -1;
    }

    private int ReadLevelKey()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) return 0;
        if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) return 1;
        if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame) return 2;
        return -1;
    }

    private void BeginLevelEntry()
    {
        playerBody.position = playerSpawn;
        playerBody.linearVelocity = Vector2.zero;
        playerBody.simulated = true;
        grounded = false;

        float halfWidth = gameCamera.orthographicSize * gameCamera.aspect;
        float cameraLeft = gameCamera.transform.position.x - halfWidth;
        float cameraRight = gameCamera.transform.position.x + halfWidth;
        Collider2D playerCollider = playerBody.GetComponent<Collider2D>();
        float inset = playerCollider != null ? playerCollider.bounds.extents.x + 0.04f : 0.3f;

        if (playerSpawn.x < cameraLeft)
        {
            entryTargetX = cameraLeft + inset + EntryExtraWalkIn;
            mode = ControlMode.Entering;
        }
        else if (playerSpawn.x > cameraRight)
        {
            entryTargetX = cameraRight - inset - EntryExtraWalkIn;
            mode = ControlMode.Entering;
        }
        else
        {
            entryTargetX = playerSpawn.x;
            mode = ControlMode.Player;
        }

        SetCharacterSprite(mode == ControlMode.Entering ? walkSpriteOne : idleSprite);
        SetStatus(mode == ControlMode.Entering ? "WALKING IN…" : PlayerInstructions());
    }

    private void OpenLevelSelector(bool completed)
    {
        modeBeforeLevelSelect = mode;
        levelComplete = completed;
        playerWasSimulatedBeforeMenu = playerBody != null && playerBody.simulated;
        if (playerBody != null) playerBody.simulated = false;
        for (int slot = 0; slot < piecesBeforeMenu.Length; slot++)
        {
            PrototypeFallingPiece piece = GetPieceAtSlot(slot);
            piecesBeforeMenu[slot] = piece;
            if (piece == null) continue;
            pieceSimulationBeforeMenu[slot] = piece.Body.simulated;
            pieceVelocityBeforeMenu[slot] = piece.Body.linearVelocity;
            piece.Body.simulated = false;
        }

        mode = ControlMode.LevelSelect;
        if (resultText != null)
        {
            resultText.fontSize = 48;
            resultText.text = completed
                ? "LEVEL COMPLETE!\nPress 1, 2, or 3 to continue"
                : "CHOOSE A LEVEL\nPress 1, 2, or 3   Esc to return";
            resultText.enabled = true;
        }
        SetCharacterSprite(idleSprite);
        SetStatus("LEVEL SELECT — press 1, 2, or 3");
    }

    private void CloseLevelSelector()
    {
        mode = modeBeforeLevelSelect;
        if (playerBody != null) playerBody.simulated = playerWasSimulatedBeforeMenu;
        for (int slot = 0; slot < piecesBeforeMenu.Length; slot++)
        {
            PrototypeFallingPiece piece = piecesBeforeMenu[slot];
            if (piece == null) continue;
            piece.Body.simulated = pieceSimulationBeforeMenu[slot];
            piece.Body.linearVelocity = pieceVelocityBeforeMenu[slot];
            piecesBeforeMenu[slot] = null;
        }
        if (activePiece == null && mode != ControlMode.Entering) SelectMostRecentPieceOrPlayer();
        if (resultText != null) resultText.enabled = false;
        SetStatus(mode == ControlMode.Entering ? "WALKING IN…" : PlayerInstructions());
    }

    private void CompleteLevel()
    {
        if (mode == ControlMode.LevelSelect) return;
        OpenLevelSelector(true);
    }

    private static void LoadLevel(int levelIndex)
    {
        string[] scenes = { "SampleScene", "Level2", "Level3" };
        SceneManager.LoadScene(scenes[Mathf.Clamp(levelIndex, 0, scenes.Length - 1)]);
    }

    private string PlayerInstructions()
    {
        return "Choose a numbered block  ·  A/D move  ·  W jump\nWASD steers blocks  ·  R rotates  ·  Esc: levels";
    }

    private void SpawnPiece(int shapeIndex)
    {
        if (activePiece != null) ForgetPiece(activePiece);
        if (GetPieceCount() >= 3)
        {
            SelectMostRecentPieceOrPlayer();
            SetStatus("MAXIMUM 3 BLOCKS — remove an RFID tag first");
            return;
        }

        keyboardPiece = CreatePiece(shapeIndex, 0f);
        keyboardShape = shapeIndex;
        keyboardSelectionOrder = ++selectionOrder;
        SetActivePiece(keyboardPiece, keyboardShape, -1);
    }

    private PrototypeFallingPiece CreatePiece(int shapeIndex, float spawnX)
    {
        GameObject pieceObject = new GameObject("Falling " + ShapeName(shapeIndex) + " Block");
        pieceObject.transform.position = new Vector3(spawnX, 3.15f, 0f);
        Rigidbody2D body = pieceObject.AddComponent<Rigidbody2D>();
        body.gravityScale = 0.35f;
        body.mass = 1f;
        body.freezeRotation = true;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        CompositeCollider2D composite = pieceObject.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;
        composite.generationType = CompositeCollider2D.GenerationType.Synchronous;

        Vector2Int[] cells = Shapes[shapeIndex];
        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity;
        float maxY = float.NegativeInfinity;
        int minCellX = cells[0].x;
        int maxCellX = cells[0].x;
        foreach (Vector2Int cell in cells)
        {
            minCellX = Mathf.Min(minCellX, cell.x);
            maxCellX = Mathf.Max(maxCellX, cell.x);
        }
        Sprite blockSprite = blockSprites[Mathf.Clamp(shapeIndex, 0, blockSprites.Length - 1)];

        foreach (Vector2Int cell in cells)
        {
            Vector2 localPosition = new Vector2(cell.x * CellSize, cell.y * CellSize);
            minX = Mathf.Min(minX, localPosition.x - CellSize * 0.5f);
            maxX = Mathf.Max(maxX, localPosition.x + CellSize * 0.5f);
            minY = Mathf.Min(minY, localPosition.y - CellSize * 0.5f);
            maxY = Mathf.Max(maxY, localPosition.y + CellSize * 0.5f);

            GameObject tile = new GameObject("Block Tile");
            tile.transform.SetParent(pieceObject.transform, false);
            tile.transform.localPosition = localPosition;
            float spriteSize = blockSprite.bounds.size.x;
            float tileScale = CellSize / spriteSize;
            tile.transform.localScale = Vector3.one * tileScale;
            SpriteRenderer renderer = tile.AddComponent<SpriteRenderer>();
            renderer.sprite = blockSprite;
            renderer.sortingOrder = 5;
            BoxCollider2D collider = tile.AddComponent<BoxCollider2D>();
            float leftInset = cell.x == minCellX ? 0.06f / tileScale : 0f;
            float rightInset = cell.x == maxCellX ? 0.06f / tileScale : 0f;
            collider.size = new Vector2(spriteSize - leftInset - rightInset, spriteSize);
            collider.offset = new Vector2((leftInset - rightInset) * 0.5f, 0f);
            collider.compositeOperation = Collider2D.CompositeOperation.Merge;
            collider.sharedMaterial = blockMaterial;
        }

        PrototypeFallingPiece piece = pieceObject.AddComponent<PrototypeFallingPiece>();
        piece.Initialize(this, body, (maxX - minX) * 0.5f, minY, maxY, landingLeeway);
        return piece;
    }

    /// <summary>Places or refreshes the block held by one of the three RFID readers.</summary>
    public void PlaceBlockFromHardware(int readerIndex, int shapeIndex)
    {
        if (readerIndex < 0 || readerIndex >= readerPieces.Length || shapeIndex < 0 ||
            shapeIndex >= Shapes.Length || mode == ControlMode.Entering || mode == ControlMode.LevelSelect) return;

        PrototypeFallingPiece existing = readerPieces[readerIndex];
        if (existing != null && readerShapes[readerIndex] == shapeIndex)
        {
            readerSelectionOrder[readerIndex] = ++selectionOrder;
            SetActivePiece(existing, shapeIndex, readerIndex);
            return;
        }

        if (existing != null) ForgetPiece(existing);
        if (GetPieceCount() >= 3)
        {
            SelectMostRecentPieceOrPlayer();
            SetStatus("MAXIMUM 3 BLOCKS — remove an RFID tag first");
            return;
        }

        PrototypeFallingPiece piece = CreatePiece(shapeIndex, GetReaderSpawnX(readerIndex));
        readerPieces[readerIndex] = piece;
        readerShapes[readerIndex] = shapeIndex;
        readerSelectionOrder[readerIndex] = ++selectionOrder;
        SetActivePiece(piece, shapeIndex, readerIndex);
    }

    /// <summary>Removes the block belonging to a reader when its tag leaves the antenna.</summary>
    public void RemoveBlockFromHardware(int readerIndex)
    {
        if (readerIndex < 0 || readerIndex >= readerPieces.Length) return;
        PrototypeFallingPiece piece = readerPieces[readerIndex];
        if (piece == null) return;

        bool wasActive = piece == activePiece;
        ForgetPiece(piece);
        if (wasActive && mode != ControlMode.LevelSelect)
            SelectMostRecentPieceOrPlayer();
    }

    private void SetActivePiece(PrototypeFallingPiece piece, int shapeIndex, int readerIndex)
    {
        activePiece = piece;
        activeShape = shapeIndex;
        activeReaderIndex = readerIndex;
        if (piece == null || mode == ControlMode.LevelSelect) return;

        if (piece.IsLanded)
        {
            mode = ControlMode.Player;
            playerBody.simulated = true;
            SetStatus("BLOCK " + (shapeIndex + 1) + " LANDED — A/D to cross\nWASD steers the most recently scanned falling block");
        }
        else
        {
            mode = ControlMode.FallingPiece;
            playerBody.linearVelocity = Vector2.zero;
            playerBody.simulated = false;
            SetStatus("BLOCK " + (shapeIndex + 1) + " FALLING — WASD steers this block\nUp to 3 RFID blocks can be active");
        }
    }

    private void ForgetPiece(PrototypeFallingPiece piece)
    {
        if (piece == null) return;
        if (keyboardPiece == piece)
        {
            keyboardPiece = null;
            keyboardShape = -1;
            keyboardSelectionOrder = 0;
        }
        for (int i = 0; i < readerPieces.Length; i++)
        {
            if (readerPieces[i] != piece) continue;
            readerPieces[i] = null;
            readerShapes[i] = -1;
            readerSelectionOrder[i] = 0;
        }
        if (activePiece == piece)
        {
            activePiece = null;
            activeShape = -1;
            activeReaderIndex = -1;
        }
        Destroy(piece.gameObject);
    }

    private int GetPieceCount()
    {
        int count = keyboardPiece != null ? 1 : 0;
        for (int i = 0; i < readerPieces.Length; i++)
            if (readerPieces[i] != null) count++;
        return count;
    }

    private PrototypeFallingPiece GetPieceAtSlot(int slot)
    {
        if (slot == 0) return keyboardPiece;
        int readerIndex = slot - 1;
        return readerIndex >= 0 && readerIndex < readerPieces.Length ? readerPieces[readerIndex] : null;
    }

    private float GetReaderSpawnX(int readerIndex)
    {
        float halfWidth = gameCamera != null ? gameCamera.orthographicSize * gameCamera.aspect : 5f;
        float spacing = Mathf.Min(3f, halfWidth * 0.5f);
        float centerX = gameCamera != null ? gameCamera.transform.position.x : 0f;
        return centerX + (readerIndex - 1) * spacing;
    }

    private void SelectMostRecentPieceOrPlayer()
    {
        PrototypeFallingPiece latest = keyboardPiece;
        int latestShape = keyboardShape;
        int latestReader = -1;
        int latestOrder = keyboardPiece != null ? keyboardSelectionOrder : -1;
        for (int i = 0; i < readerPieces.Length; i++)
        {
            if (readerPieces[i] == null || readerSelectionOrder[i] < latestOrder) continue;
            latest = readerPieces[i];
            latestShape = readerShapes[i];
            latestReader = i;
            latestOrder = readerSelectionOrder[i];
        }

        if (latest != null)
        {
            SetActivePiece(latest, latestShape, latestReader);
            return;
        }

        activePiece = null;
        activeShape = -1;
        activeReaderIndex = -1;
        if (mode != ControlMode.Entering && mode != ControlMode.LevelSelect)
        {
            mode = ControlMode.Player;
            playerBody.simulated = true;
            SetStatus("NO FALLING BLOCK — WASD moves the player\nEsc: choose a level");
        }
    }

    private void SteerPiece()
    {
        if (activePiece == null || activePiece.IsLanded) return;
        Keyboard keyboard = Keyboard.current;
        float horizontal = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        Vector2 velocity = activePiece.Body.linearVelocity;
        velocity.x = horizontal * blockSpeed;
        if (keyboard.wKey.isPressed) velocity.y = blockSpeed;
        else if (keyboard.sKey.isPressed) velocity.y = -blockDropSpeed;
        else velocity.y = Mathf.Max(velocity.y, -blockFallSpeed);
        activePiece.Body.linearVelocity = velocity;
        if (activePiece.IsTouchingSurface)
            SetStatus("BLOCK " + (activeShape + 1) + " TOUCHDOWN — steer during the lock delay");
        else
            SetStatus("BLOCK " + (activeShape + 1) + " FALLING — WASD steers the most recently scanned block\nUp to 3 blocks can be active");
    }

    public void PieceLanded(PrototypeFallingPiece piece)
    {
        if (piece != activePiece || mode != ControlMode.FallingPiece) return;
        mode = ControlMode.Player;
        playerBody.simulated = true;
        SetStatus("BRIDGE READY — A/D to cross\nEsc: choose a level");
    }

    private void RemoveActivePiece()
    {
        if (activePiece != null) ForgetPiece(activePiece);
        SelectMostRecentPieceOrPlayer();
        if (activePiece != null)
            SetStatus("BLOCK REMOVED — WASD steers the most recently scanned block");
    }

    private void RestartLevel()
    {
        if (keyboardPiece != null) Destroy(keyboardPiece.gameObject);
        for (int i = 0; i < readerPieces.Length; i++)
        {
            if (readerPieces[i] != null) Destroy(readerPieces[i].gameObject);
            readerPieces[i] = null;
            readerShapes[i] = -1;
            readerSelectionOrder[i] = 0;
        }
        keyboardPiece = null;
        keyboardShape = -1;
        keyboardSelectionOrder = 0;
        activePiece = null;
        activeShape = -1;
        activeReaderIndex = -1;
        mode = ControlMode.Player;
        playerBody.simulated = true;
        playerBody.position = new Vector2(entryTargetX, playerSpawn.y);
        playerBody.linearVelocity = Vector2.zero;
        grounded = false;
        if (resultText != null) resultText.enabled = false;
        SetCharacterSprite(idleSprite);
        SetStatus("LEVEL RESET — back at the start\n" + PlayerInstructions());
    }

    private void RemoveNonActivePiecesAtScreenEdges()
    {
        if (gameCamera == null) return;
        if (keyboardPiece != null && keyboardPiece != activePiece && keyboardPiece.TouchesScreenEdge(gameCamera))
            ForgetPiece(keyboardPiece);
        for (int i = 0; i < readerPieces.Length; i++)
        {
            PrototypeFallingPiece piece = readerPieces[i];
            if (piece != null && piece != activePiece && piece.TouchesScreenEdge(gameCamera))
                ForgetPiece(piece);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (goalTilemap != null && other.GetComponent<Tilemap>() == goalTilemap)
            CompleteLevel();
    }

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
    }

    private static string ShapeName(int shapeIndex)
    {
        string[] names = { "I bridge", "O block", "T block", "J block", "L block", "S block", "Z block" };
        return names[Mathf.Clamp(shapeIndex, 0, names.Length - 1)];
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        for (int i = 0; i < collision.contactCount; i++)
        {
            if (collision.GetContact(i).normal.y > 0.55f)
            {
                grounded = true;
                return;
            }
        }
    }

    private void OnCollisionExit2D(Collision2D collision)
    {
        grounded = false;
    }
}

public sealed class PrototypeFallingPiece : MonoBehaviour
{
    public Rigidbody2D Body { get; private set; }
    public bool IsLanded { get; private set; }
    public bool IsTouchingSurface => touchingGround;

    private AlternativeControllerPrototype owner;
    private float landingLeeway;
    private float lockAtTime;
    private bool touchingGround;
    private CompositeCollider2D pieceCollider;
    private readonly Collider2D[] overlapBuffer = new Collider2D[64];

    public void Initialize(AlternativeControllerPrototype controller, Rigidbody2D body,
        float shapeHalfWidth, float shapeBottom, float shapeTop, float gracePeriod)
    {
        owner = controller;
        Body = body;
        pieceCollider = GetComponent<CompositeCollider2D>();
        landingLeeway = Mathf.Max(0f, gracePeriod);
    }

    private void Update()
    {
        if (!IsLanded && touchingGround && Time.time >= lockAtTime) LockInPlace();
    }

    public bool TouchesScreenEdge(Camera camera)
    {
        float halfHeight = camera.orthographicSize;
        float viewHalfWidth = halfHeight * camera.aspect;
        Bounds bounds = pieceCollider.bounds;
        return bounds.min.x <= camera.transform.position.x - viewHalfWidth + 0.02f ||
               bounds.max.x >= camera.transform.position.x + viewHalfWidth - 0.02f ||
               bounds.max.y >= camera.transform.position.y + halfHeight - 0.02f ||
               bounds.min.y <= camera.transform.position.y - halfHeight + 0.02f;
    }

    public bool TryRotate()
    {
        if (IsLanded || Body == null || pieceCollider == null) return false;

        float originalRotation = Body.rotation;
        float candidateRotation = originalRotation + 90f;
        ContactFilter2D filter = new ContactFilter2D();
        filter.NoFilter();
        filter.useTriggers = true;

        Body.rotation = candidateRotation;
        Physics2D.SyncTransforms();
        int overlapCount = pieceCollider.Overlap(filter, overlapBuffer);
        bool blocked = false;
        for (int i = 0; i < overlapCount; i++)
        {
            Collider2D other = overlapBuffer[i];
            if (other == null || other.transform.root == transform.root) continue;
            if (pieceCollider.Distance(other).isOverlapped)
            {
                blocked = true;
                break;
            }
        }

        Body.rotation = blocked ? originalRotation : candidateRotation;
        Physics2D.SyncTransforms();
        return !blocked;
    }

    private void OnCollisionEnter2D(Collision2D collision) => TrackGroundContact(collision);
    private void OnCollisionStay2D(Collision2D collision) => TrackGroundContact(collision);

    private void OnCollisionExit2D(Collision2D collision)
    {
        touchingGround = false;
        lockAtTime = 0f;
    }

    private void TrackGroundContact(Collision2D collision)
    {
        if (IsLanded || touchingGround) return;
        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint2D contact = collision.GetContact(i);
            if (contact.normal.y > 0.55f)
            {
                touchingGround = true;
                lockAtTime = Time.time + landingLeeway;
                return;
            }
        }
    }

    private void LockInPlace()
    {
        IsLanded = true;
        touchingGround = false;
        Body.linearVelocity = Vector2.zero;
        Body.bodyType = RigidbodyType2D.Kinematic;
        owner.PieceLanded(this);
    }
}
