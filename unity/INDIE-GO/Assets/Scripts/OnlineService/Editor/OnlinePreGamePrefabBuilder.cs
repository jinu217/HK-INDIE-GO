using System;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;
using Object = UnityEngine.Object;

namespace YutArena.Online.Editor
{
    public static class OnlinePreGamePrefabBuilder
    {
        private const string Root = "Assets/Scripts/OnlineService/";
        private const string Output = Root + "Resources/OnlinePreGame.prefab";
        private static readonly Color Ink = new Color32(41, 34, 25, 255);
        private static readonly Color Muted = new Color32(85, 68, 43, 255);
        private static readonly Color Paper = new Color32(253, 245, 226, 255);
        private static readonly Dictionary<string, Sprite> Sprites = new();
        private static TMP_FontAsset font;

        [MenuItem("Tools/INDIE-GO/온라인 UI 프리팹 처음 생성")]
        public static void Build()
        {
            bool replace = Array.IndexOf(Environment.GetCommandLineArgs(), "-regenerateOnlinePreGame") >= 0;
            if (!replace && AssetDatabase.LoadAssetAtPath<GameObject>(Output) != null)
                throw new InvalidOperationException("이미 생성된 온라인 UI 프리팹입니다. 프리팹을 열어 직접 편집하세요.");
            if (!AssetDatabase.IsValidFolder(Root + "Resources"))
                AssetDatabase.CreateFolder(Root.TrimEnd('/'), "Resources");

            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Root + "OnlineLobbyFont.asset");
            if (font == null) throw new InvalidOperationException("온라인 TMP 폰트가 필요합니다.");
            Sprites.Clear();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "Sprites" }))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
                if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single ||
                    !importer.alphaIsTransparency || importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                Sprites.Add(sprite.name, sprite);
            }

            var root = new GameObject("OnlinePreGame", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster), typeof(OnlinePreGameView));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 110;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

                var so = new SerializedObject(root.GetComponent<OnlinePreGameView>());
                var backdrop = Stretch("InputBackdrop", root.transform).gameObject.AddComponent<Image>();
                backdrop.color = new Color(0, 0, 0, 0.52f);
                Set(so, "backdrop", backdrop.gameObject);
                var stage = Box("Screens_1920x1080", root.transform, 0, 0, 1920, 1080);
                stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
                stage.pivot = new Vector2(0.5f, 0.5f);
                stage.anchoredPosition = Vector2.zero;
                var runner = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "OnlineLobbyRunner.prefab");
                Set(so, "runnerPrefab", runner != null ? runner.GetComponent<NetworkRunner>() : null);
                if (so.FindProperty("runnerPrefab").objectReferenceValue == null)
                    throw new InvalidOperationException("OnlineLobbyRunner 프리팹이 필요합니다.");
                BuildConnect(so, stage);
                BuildMenu(so, stage);
                BuildCreate(so, stage);
                BuildList(so, stage);
                BuildPassword(so, stage);
                BuildLobby(so, stage);
                so.ApplyModifiedPropertiesWithoutUndo();
                foreach (Transform panel in stage)
                    panel.gameObject.SetActive(panel.name == "02_MultiplayerMenu");
                // Use a saved prefab so artwork, labels, references and layout remain editable.
                if (PrefabUtility.SaveAsPrefabAsset(root, Output) == null)
                    throw new InvalidOperationException("온라인 UI 프리팹을 저장하지 못했습니다.");
                AssetDatabase.SaveAssets();
                Debug.Log($"온라인 UI 프리팹 저장 완료: {Output}");
            }
            finally { Object.DestroyImmediate(root); Sprites.Clear(); }
        }

        private static void BuildConnect(SerializedObject so, Transform stage)
        {
            var panel = Art("01_Connect", stage, "connect_panel", 540, 315, 840, 450).rectTransform;
            Set(so, "connectPanel", panel.gameObject);
            Label("Title", panel, "온라인 연결", 120, 56, 600, 58, 42);
            Art("Divider", panel, "divider", 245, 123, 350, 12);
            var diamonds = so.FindProperty("connectionDiamonds");
            diamonds.arraySize = 3;
            for (int i = 0; i < 3; i++)
                diamonds.GetArrayElementAtIndex(i).objectReferenceValue = Art("LoadingDiamond" + (i + 1), panel,
                    i == 0 ? "diamond_active" : "diamond_empty", 354 + i * 51, 180, 30, 30);
            Set(so, "activeDiamond", Sprite("diamond_active"));
            Set(so, "emptyDiamond", Sprite("diamond_empty"));
            Set(so, "connectionText", Label("Status", panel, "멀티플레이 서비스에 연결 중입니다…", 105, 231, 630, 75, 27));
            Set(so, "connectCancel", Click("Cancel", panel, "button_cancel", "취소", 245, 336, 350, 80, true));
        }

        private static void BuildMenu(SerializedObject so, Transform stage)
        {
            var panel = Art("02_MultiplayerMenu", stage, "main", 180, 90, 1560, 900).rectTransform;
            Set(so, "menuPanel", panel.gameObject);
            Label("Title", panel, "멀티플레이", 330, 55, 900, 72, 57);
            var badge = Art("StatusBadge", panel, "status_badge", 590, 166, 380, 64).rectTransform;
            Art("StatusDot", badge, "status_dot", 23, 20, 22, 22);
            Label("ConnectedLabel", badge, "온라인 연결 완료", 49, 3, 304, 58, 28);
            Set(so, "createMenu", Card("CreateRoom", panel, "icon_create", "방 만들기", "내가 방장이 되어 친구를 초대합니다.", 120));
            Set(so, "listMenu", Card("JoinRoom", panel, "icon_join", "방 참가하기", "열린 방을 찾거나 방 코드를 입력합니다.", 780));
            Set(so, "menuBack", Click("Back", panel, "button_cancel", "뒤로", 1155, 794, 350, 80, true));
        }

        private static Button Card(string name, Transform parent, string icon, string title, string detail, int x)
        {
            var button = Click(name, parent, "card_normal", null, x, 274, 600, 450);
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = Sprite("card_selected"), selectedSprite = Sprite("card_selected"), pressedSprite = Sprite("card_selected") };
            Art("Icon", button.transform, icon, 225, 45, 150, 170, true);
            Label("Title", button.transform, title, 37, 226, 526, 77, 53);
            Art("Divider", button.transform, "divider", 220, 319, 160, 8);
            Label("Description", button.transform, detail, 32, 347, 536, 53, 25);
            return button;
        }

        private static void BuildCreate(SerializedObject so, Transform stage)
        {
            var panel = Art("03_CreateRoom", stage, "create", 360, 100, 1200, 880).rectTransform;
            Set(so, "createPanel", panel.gameObject);
            Label("Title", panel, "방 만들기", 220, 50, 760, 70, 52);
            Art("TopDivider", panel, "divider", 340, 122, 520, 13);
            FieldLabel("RoomNameLabel", panel, "방 이름", 163);
            Set(so, "roomName", Input("RoomName", panel, "윷 아레나에 놀러 오세요", 360, 163, 720, 68, 40, "새 윷 아레나 방"));
            FieldLabel("NicknameLabel", panel, "닉네임", 239);
            Set(so, "hostNickname", Input("Nickname", panel, "닉네임을 입력하세요", 360, 239, 720, 68, 20, "방장"));
            FieldLabel("VisibilityLabel", panel, "방 공개 여부", 319);
            Set(so, "publicButton", Click("Public", panel, "public_selected", "공개", 360, 316, 350, 76, true));
            Set(so, "unlistedButton", Click("Unlisted", panel, "public_normal", "비공개", 730, 316, 350, 76));
            Set(so, "optionActive", Sprite("public_selected")); Set(so, "optionInactive", Sprite("public_normal"));
            Set(so, "passwordToggle", Click("EnablePassword", panel, "checkbox_off", null, 360, 407, 48, 48));
            Set(so, "checkboxOn", Sprite("checkbox_on")); Set(so, "checkboxOff", Sprite("checkbox_off"));
            Label("PasswordToggleLabel", panel, "비밀번호 사용", 423, 409, 250, 45, 27, TextAlignmentOptions.MidlineLeft);
            FieldLabel("PasswordLabel", panel, "비밀번호", 471);
            Set(so, "createPassword", Input("Password", panel, "최대 24자", 360, 471, 720, 68, 24, password: true, rightReserve: 74));
            Set(so, "createEye", Click("ShowPassword", panel, "eye_hide", null, 1014, 485, 48, 40));
            Set(so, "eyeShow", Sprite("eye_show")); Set(so, "eyeHide", Sprite("eye_hide"));
            FieldLabel("RoomRulesLabel", panel, "정원 · 대전", 558);
            Set(so, "capacityOption", Click("Capacity", panel, "public_normal", "4명", 360, 552, 230, 64, false, "capacityText", so));
            Set(so, "compositionOption", Click("Composition", panel, "public_normal", "개인전", 610, 552, 470, 64, false, "compositionText", so));
            Art("BottomDivider", panel, "divider", 340, 648, 520, 13);
            Set(so, "createMessage", Label("Status", panel, "", 108, 673, 984, 45, 25));
            Set(so, "createSubmit", Click("Submit", panel, "button_primary", "방 만들기", 222, 751, 350, 80, true));
            Set(so, "createBack", Click("Back", panel, "button_cancel", "뒤로", 628, 751, 350, 80, true));
        }

        private static void FieldLabel(string name, Transform panel, string text, int y) =>
            Label(name, panel, text, 105, y, 230, 68, 28, TextAlignmentOptions.MidlineLeft);

        private static void BuildList(SerializedObject so, Transform stage)
        {
            var panel = Art("04_RoomList", stage, "main", 180, 90, 1560, 900).rectTransform;
            Set(so, "listPanel", panel.gameObject);
            Label("Title", panel, "방 목록", 80, 52, 550, 70, 53, TextAlignmentOptions.MidlineLeft);
            Label("NicknameLabel", panel, "닉네임", 720, 109, 160, 55, 26, TextAlignmentOptions.MidlineRight);
            Set(so, "joinNickname", Input("Nickname", panel, "닉네임", 897, 110, 340, 52, 20, "참가자"));
            var refresh = Click("Refresh", panel, "status_badge", "새로고침", 1265, 109, 200, 54);
            Art("Icon", refresh.transform, "icon_refresh", 14, 11, 32, 32, true);
            AddLabelInset(refresh, 32);
            Set(so, "refresh", refresh);
            Set(so, "listMessage", Label("Status", panel, "", 80, 167, 1370, 38, 26, TextAlignmentOptions.MidlineLeft));
            var header = Art("FixedHeader", panel, "header_row", 80, 206, 1360, 62).rectTransform;
            Columns(header, "방 이름", "모드", "맵", "인원", "상태");
            Art("ViewportFrame", panel, "viewport", 60, 262, 1400, 380);
            var scrollRoot = Box("RoomScroll", panel, 80, 268, 1360, 368);
            var scroll = scrollRoot.gameObject.AddComponent<ScrollRect>();
            var viewport = Stretch("Viewport", scrollRoot);
            viewport.gameObject.AddComponent<Image>().color = Color.white;
            viewport.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var content = Stretch("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var track = Art("Scrollbar", panel, "scroll_track", 1470, 262, 20, 380);
            track.raycastTarget = true;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            var sliding = Stretch("SlidingArea", track.rectTransform);
            sliding.offsetMin = new Vector2(2, 2);
            sliding.offsetMax = new Vector2(-2, -2);
            var handle = Stretch("Handle", sliding).gameObject.AddComponent<Image>();
            handle.sprite = Sprite("scroll_thumb");
            handle.raycastTarget = true;
            scrollbar.handleRect = handle.rectTransform;
            scrollbar.targetGraphic = handle;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.verticalScrollbar = scrollbar;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 44;
            Set(so, "rows", content);
            var template = BuildRow(Box("Templates", panel, 0, 0, 1360, 76));
            template.transform.parent.gameObject.SetActive(false);
            template.gameObject.SetActive(false);
            Set(so, "rowTemplate", template);
            Set(so, "emptyList", Label("EmptyMessage", viewport, "아직 참가할 수 있는 공개 방이 없습니다.", 30, 120, 1300, 95, 34));
            Set(so, "joinSelected", Click("JoinSelected", panel, "button_primary", "선택한 방 참가", 58, 659, 350, 80, true));
            Art("Divider", panel, "divider", 430, 747, 700, 24);
            Set(so, "joinCode", Click("JoinByCode", panel, "button_primary", "코드로 참가", 58, 779, 350, 80, true));
            Set(so, "roomCode", Input("RoomCode", panel, "공유받은 방 코드를 입력하세요", 433, 785, 720, 68, 36));
            Set(so, "listBack", Click("Back", panel, "button_cancel", "뒤로", 1210, 779, 285, 80, true));
        }

        private static OnlinePreGameRow BuildRow(Transform parent)
        {
            var button = Click("RoomRowTemplate", parent, "row_normal", null, 0, 0, 1360, 76);
            var row = button.gameObject.AddComponent<OnlinePreGameRow>();
            var so = new SerializedObject(row);
            Set(so, "background", button.image); Set(so, "select", button);
            Set(so, "normal", Sprite("row_normal")); Set(so, "selected", Sprite("row_selected"));
            var labels = Columns(button.transform, "친구의 윷 아레나", "클래식", "기본 맵", "2/4", "대기 중");
            string[] fields = { "nameLabel", "modeLabel", "mapLabel", "countLabel", "stateLabel" };
            for (int i = 0; i < fields.Length; i++) Set(so, fields[i], labels[i]);
            Set(so, "lockIcon", Art("PasswordLock", button.transform, "icon_lock", 1265, 20, 28, 32, true).gameObject);
            so.ApplyModifiedPropertiesWithoutUndo();
            return row;
        }

        private static TMP_Text[] Columns(Transform parent, string title, string mode, string map, string count, string state) =>
            new TMP_Text[]
            {
                Label("RoomName", parent, title, 42, 0, 490, 62, 27, TextAlignmentOptions.MidlineLeft),
                Label("Mode", parent, mode, 541, 0, 208, 62, 26),
                Label("Map", parent, map, 756, 0, 192, 62, 26),
                Label("Players", parent, count, 949, 0, 125, 62, 26),
                Label("State", parent, state, 1075, 0, 176, 62, 26)
            };

        private static void BuildPassword(SerializedObject so, Transform stage)
        {
            var overlay = Stretch("05_Password", stage);
            var shade = overlay.gameObject.AddComponent<Image>();
            shade.color = new Color(0, 0, 0, 0.55f);
            Set(so, "passwordPanel", overlay.gameObject);
            var panel = Art("Dialog", overlay, "password", 540, 265, 840, 550).rectTransform;
            Label("Title", panel, "비밀번호 입력", 100, 26, 640, 70, 48);
            Art("TopDivider", panel, "divider", 240, 75, 360, 12);
            Art("RoomNameBadge", panel, "status_badge", 169, 121, 502, 64);
            Set(so, "passwordRoomName", Label("RoomName", panel, "참가할 방", 198, 121, 443, 62, 29));
            Label("PasswordLabel", panel, "비밀번호", 92, 240, 164, 68, 29);
            Set(so, "joinPassword", Input("PasswordInput", panel, "방 비밀번호를 입력하세요", 250, 240, 520, 68, 24, password: true, rightReserve: 67));
            Set(so, "passwordEye", Click("ShowPassword", panel, "eye_hide", null, 711, 253, 48, 40));
            Set(so, "passwordMessage", Label("Status", panel, "", 79, 317, 680, 60, 26));
            Art("BottomDivider", panel, "divider", 240, 382, 360, 12);
            Set(so, "passwordSubmit", Click("Join", panel, "button_primary", "입장", 94, 425, 300, 80, true));
            Set(so, "passwordBack", Click("Back", panel, "button_cancel", "취소", 446, 425, 300, 80, true));
        }

        private static void BuildLobby(SerializedObject so, Transform stage)
        {
            var panel = Art("06_WaitingRoom", stage, "main", 180, 90, 1560, 900).rectTransform;
            Set(so, "lobbyPanel", panel.gameObject);
            Label("Title", panel, "온라인 대기실", 85, 56, 700, 75, 52, TextAlignmentOptions.MidlineLeft);
            Set(so, "lobbyTitle", Label("RoomName", panel, "새 윷 아레나 방", 86, 136, 700, 62, 35, TextAlignmentOptions.MidlineLeft));
            var bar = Art("RoomCodeBar", panel, "lobby_code_bar", 792, 67, 696, 75).rectTransform;
            Set(so, "lobbyCode", Label("RoomCode", bar, "방 코드", 19, 6, 305, 62, 21, TextAlignmentOptions.MidlineLeft));
            Set(so, "copy", Click("Copy", bar, "lobby_copy", "복사", 332, 16, 104, 45));
            var invite = Click("Invite", bar, "lobby_invite", "친구 초대", 470, 14, 201, 49, true);
            AddLabelInset(invite, 39);
            Art("InviteIcon", invite.transform, "lobby_invite_icon", 16, 10, 32, 27, true);
            Set(so, "invite", invite);
            Label("RulesTitle", panel, "방 설정", 83, 217, 380, 48, 33, TextAlignmentOptions.MidlineLeft);
            Set(so, "modeOption", Click("Mode", panel, "public_normal", "클래식", 80, 271, 340, 68, false, "modeText", so));
            Set(so, "mapOption", Click("Map", panel, "public_normal", "랜덤", 427, 271, 340, 68, false, "mapText", so));
            Set(so, "lobbyCompositionOption", Click("Composition", panel, "public_normal", "개인전", 775, 271, 390, 68, false, "lobbyCompositionText", so));
            Set(so, "lobbyConditions", Label("RulesSummary", panel, "정원 4명", 1170, 271, 320, 68, 25));
            var seats = so.FindProperty("seats");
            seats.arraySize = 4;
            for (int i = 0; i < 4; i++)
            {
                var seat = Art("PlayerSeat" + (i + 1), panel, "card_normal", 80 + 351 * i, 385, 344, 260).rectTransform;
                Label("SeatNumber", seat, (i + 1) + "P", 21, 33, 300, 56, 43);
                var element = seats.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("nameLabel").objectReferenceValue = Label("Nickname", seat, "참가자 대기 중", 23, 106, 296, 59, 28);
                element.FindPropertyRelative("statusLabel").objectReferenceValue = Label("ReadyState", seat, "—", 23, 174, 296, 53, 23);
            }
            Set(so, "teamOne", Click("JoinTeam1", panel, "public_normal", "1팀", 81, 660, 164, 55));
            Set(so, "teamTwo", Click("JoinTeam2", panel, "public_normal", "2팀", 262, 660, 164, 55));
            Set(so, "lobbyMessage", Label("Status", panel, "", 439, 650, 1040, 69, 25));
            Set(so, "quit", Click("Leave", panel, "button_cancel", "나가기", 82, 779, 350, 80, true));
            Set(so, "ready", Click("Ready", panel, "button_primary", "준비", 1130, 779, 350, 80, true, "readyText", so));
            Set(so, "start", Click("Start", panel, "button_primary", "게임 시작", 1130, 779, 350, 80, true));
        }

        private static Sprite Sprite(string name) => Sprites[name];
        private static void AddLabelInset(Button button, float inset)
        {
            var rect = button.GetComponentInChildren<TMP_Text>().rectTransform;
            rect.anchoredPosition += new Vector2(inset, 0);
            rect.sizeDelta -= new Vector2(inset, 0);
        }
        private static void Set(SerializedObject so, string field, Object value) =>
            (so.FindProperty(field) ?? throw new InvalidOperationException("Unknown field: " + field)).objectReferenceValue = value;

        private static RectTransform Box(string name, Transform parent, float x, float y, float w, float h)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        private static RectTransform Stretch(string name, Transform parent)
        {
            var rect = Box(name, parent, 0, 0, 0, 0);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static Image Art(string name, Transform parent, string sprite, float x, float y, float w, float h, bool keepAspect = false)
        {
            var image = Box(name, parent, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = Sprite(sprite);
            image.raycastTarget = false;
            image.preserveAspect = keepAspect;
            return image;
        }

        private static TextMeshProUGUI Label(string name, Transform parent, string text, float x, float y, float w, float h, int size,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center, bool light = false)
        {
            var label = Box(name, parent, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = size;
            label.fontSizeMax = size;
            label.fontSizeMin = size * 0.64f;
            label.enableAutoSizing = true;
            label.alignment = alignment;
            label.color = light ? Paper : Ink;
            label.richText = false;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }

        private static Button Click(string name, Transform parent, string sprite, string text, float x, float y, float w, float h,
            bool light = false, string textField = null, SerializedObject owner = null)
        {
            var art = Art(name, parent, sprite, x, y, w, h);
            art.raycastTarget = true;
            var button = art.gameObject.AddComponent<Button>();
            button.targetGraphic = art;
            if (text != null)
            {
                var label = Label("Label", art.transform, text, 12, 0, w - 24, h, w < 220 ? 23 : 32,
                    TextAlignmentOptions.Center, light);
                if (textField != null) Set(owner, textField, label);
            }
            return button;
        }

        private static TMP_InputField Input(string name, Transform parent, string placeholder, float x, float y, float w, float h,
            int limit, string value = "", bool password = false, int rightReserve = 18)
        {
            var art = Art(name, parent, "input_blank", x, y, w, h);
            art.raycastTarget = true;
            var input = art.gameObject.AddComponent<TMP_InputField>();
            var viewport = Box("TextArea", art.transform, 23, 0, w - 23 - rightReserve, h);
            viewport.gameObject.AddComponent<RectMask2D>();
            var text = Label("Text", viewport, value, 0, 0, w - 23 - rightReserve, h, h < 60 ? 24 : 29, TextAlignmentOptions.MidlineLeft);
            var hint = Label("Placeholder", viewport, placeholder, 0, 0, w - 23 - rightReserve, h, h < 60 ? 22 : 26, TextAlignmentOptions.MidlineLeft);
            hint.color = Muted;
            input.targetGraphic = art;
            input.textViewport = viewport;
            input.textComponent = text;
            input.placeholder = hint;
            input.fontAsset = font;
            input.characterLimit = limit;
            input.lineType = TMP_InputField.LineType.SingleLine;
            if (password) input.inputType = TMP_InputField.InputType.Password;
            input.text = value;
            return input;
        }
    }
}
