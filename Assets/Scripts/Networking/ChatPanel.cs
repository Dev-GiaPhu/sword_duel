using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Builds the all-chat UI at runtime. This keeps the existing scene/prefab
/// usable while still providing a polished, responsive chat panel.
/// </summary>
public sealed class ChatPanel : MonoBehaviour
{
    private static ChatPanel instance;
    private GameObject panel;
    private TMP_InputField input;
    private RectTransform messageContent;
    private ScrollRect scrollRect;
    private CanvasGroup panelGroup;
    private Coroutine fadeRoutine;
    private GameObject toast;
    private TMP_Text toastText;
    private CanvasGroup toastGroup;
    private Coroutine toastRoutine;
    private Button openButton;
    private bool matchReady;

    // Muted iron, wood and brass colours to match the medieval arena.
    private static readonly Color PanelColor = new(0.075f, 0.052f, 0.036f, 0.98f);
    private static readonly Color ButtonColor = new(0.47f, 0.29f, 0.11f, 0.98f);
    private static readonly Color AccentColor = new(0.86f, 0.65f, 0.29f, 1f);
    private static readonly Color TextColor = new(0.92f, 0.84f, 0.66f, 1f);

    public static bool IsChatOpen { get; private set; }

    public static bool IsPointerOverChatUi()
    {
        if (instance == null || Mouse.current == null)
        {
            return false;
        }

        var screenPosition = Mouse.current.position.ReadValue();
        return ContainsPointer(instance.toast, screenPosition) ||
               ContainsPointer(instance.panel, screenPosition) ||
               (instance.openButton != null && RectTransformUtility.RectangleContainsScreenPoint(
                   instance.openButton.GetComponent<RectTransform>(), screenPosition, null));
    }

    private static bool ContainsPointer(GameObject target, Vector2 screenPosition)
    {
        if (target == null || !target.activeInHierarchy)
        {
            return false;
        }

        var rect = target.GetComponent<RectTransform>();
        return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, null);
    }

    public static void EnsureOverlay()
    {
        if (instance != null)
        {
            return;
        }

        var overlay = new GameObject("ChatOverlayRuntime");
        var rect = overlay.AddComponent<RectTransform>();
        rect.localScale = Vector3.one;

        var canvas = overlay.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 20;

        var scaler = overlay.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        overlay.AddComponent<GraphicRaycaster>();
        overlay.AddComponent<ChatPanel>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        BuildUi();
        SetPanelVisible(false, false);
        SetMatchReady(false);
    }

    private void OnEnable() => NetworkPlayer.ChatMessageReceived += AddMessage;
    private void OnDisable()
    {
        NetworkPlayer.ChatMessageReceived -= AddMessage;
        GameController.ChatMessageReceived -= AddMessage;
        NetworkPlayer.MatchReadyChanged -= SetMatchReady;
    }

    private void Start()
    {
        NetworkPlayer.MatchReadyChanged += SetMatchReady;
        GameController.ChatMessageReceived += AddMessage;
        SetMatchReady(NetworkPlayer.CurrentMatchReady);
    }

    private void Update()
    {
        var ready = NetworkManager.Singleton != null &&
                    NetworkManager.Singleton.IsListening &&
                    FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Length >= 2;
        if (ready != matchReady)
        {
            SetMatchReady(ready);
        }

        if (Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame &&
            panel != null && panel.activeSelf)
        {
            SetPanelVisible(false, true);
        }
    }

    private void BuildUi()
    {
        openButton = CreateButton(transform, "ChatButton", "CHAT", new Vector2(18, 18), new Vector2(112, 42));
        openButton.onClick.AddListener(() => SetPanelVisible(!panel.activeSelf, true));

        panel = new GameObject("AllChatPanel", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(CanvasGroup));
        panel.transform.SetParent(transform, false);
        var panelRect = (RectTransform)panel.transform;
        panelRect.anchorMin = new Vector2(0, 0);
        panelRect.anchorMax = new Vector2(0, 0);
        panelRect.pivot = new Vector2(0, 0);
        panelRect.anchoredPosition = new Vector2(18, 70);
        panelRect.sizeDelta = new Vector2(340, 330);
        panel.GetComponent<Image>().color = PanelColor;
        var panelOutline = panel.GetComponent<Outline>();
        panelOutline.effectColor = new Color(.84f, .58f, .22f, .65f);
        panelOutline.effectDistance = new Vector2(2, -2);
        panelGroup = panel.GetComponent<CanvasGroup>();
        CreateToast();

        var header = new GameObject("Header", typeof(RectTransform), typeof(Image));
        header.transform.SetParent(panel.transform, false);
        SetRect((RectTransform)header.transform, new Vector2(0, -2), new Vector2(0, 48), new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 1), new Vector2(1, 1));
        header.GetComponent<Image>().color = new Color(.18f, .105f, .05f, .9f);

        var title = CreateText(panel.transform, "KÊNH CHUNG", 19, FontStyles.Bold, AccentColor);
        SetRect(title.rectTransform, new Vector2(18, -14), new Vector2(-56, 38), new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(1, 1));

        var close = CreateButton(panel.transform, "Close", "×", Vector2.zero, new Vector2(38, 34));
        SetRect(close.GetComponent<RectTransform>(), new Vector2(-50, -14), new Vector2(38, 34), new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1));
        close.onClick.AddListener(() => SetPanelVisible(false, true));

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewport.transform.SetParent(panel.transform, false);
        var viewportRect = (RectTransform)viewport.transform;
        SetRect(viewportRect, new Vector2(14, 58), new Vector2(-28, -108), new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 1));
        viewport.GetComponent<Image>().color = new Color(0, 0, 0, 0.16f);

        var content = new GameObject("Messages", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        messageContent = (RectTransform)content.transform;
        messageContent.anchorMin = new Vector2(0, 1);
        messageContent.anchorMax = new Vector2(1, 1);
        messageContent.pivot = new Vector2(.5f, 1);
        messageContent.sizeDelta = new Vector2(0, 0);
        var layout = content.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(10, 10, 10, 10);
        layout.spacing = 6;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scrollObject = viewport.AddComponent<ScrollRect>();
        scrollRect = scrollObject;
        scrollRect.content = messageContent;
        scrollRect.viewport = viewportRect;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 28;

        input = CreateInput(panel.transform);
        var send = CreateButton(panel.transform, "Send", "GỬI", Vector2.zero, new Vector2(72, 40));
        SetRect(send.GetComponent<RectTransform>(), new Vector2(-86, 16), new Vector2(72, 40), new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0));
        send.onClick.AddListener(SendCurrentMessage);
        input.onSubmit.AddListener(_ => SendCurrentMessage());
    }

    private TMP_InputField CreateInput(Transform parent)
    {
        var go = new GameObject("MessageInput", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(TMP_InputField));
        go.transform.SetParent(parent, false);
        SetRect((RectTransform)go.transform, new Vector2(14, 16), new Vector2(-100, 40), new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(1, 0));
        go.GetComponent<Image>().color = new Color(0.16f, 0.11f, 0.07f, 1f);
        go.GetComponent<Outline>().effectColor = new Color(.62f, .42f, .17f, .5f);
        go.GetComponent<Outline>().effectDistance = new Vector2(1, -1);
        var field = go.GetComponent<TMP_InputField>();
        var text = CreateText(go.transform, "", 15, FontStyles.Normal, TextColor);
        SetRect(text.rectTransform, new Vector2(12, 0), new Vector2(-24, 0), Vector2.zero, Vector2.one, new Vector2(0, .5f), new Vector2(1, .5f));
        text.textWrappingMode = TextWrappingModes.Normal;
        var placeholder = CreateText(go.transform, "Viết tin nhắn...", 15, FontStyles.Normal, new Color(.72f, .62f, .45f, .72f));
        SetRect(placeholder.rectTransform, new Vector2(12, 0), new Vector2(-24, 0), Vector2.zero, Vector2.one, new Vector2(0, .5f), new Vector2(1, .5f));
        field.textComponent = text;
        field.placeholder = placeholder;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.characterLimit = 480;
        return field;
    }

    private void SendCurrentMessage()
    {
        if (input == null || string.IsNullOrWhiteSpace(input.text)) return;
        var controller = GameController.Instance ?? FindFirstObjectByType<GameController>();
        if (controller == null || !controller.IsSpawned || !controller.IsClient)
        {
            AddMessage("System", "Chưa kết nối vào trận.");
            return;
        }
        controller.SendChatMessage(input.text);
        input.text = string.Empty;
        input.ActivateInputField();
    }

    private void AddMessage(string sender, string message)
    {
        if (messageContent == null) return;
        var rowObject = new GameObject("MessageBubble", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(LayoutElement));
        rowObject.transform.SetParent(messageContent, false);
        var row = (RectTransform)rowObject.transform;
        row.anchorMin = new Vector2(0, 1);
        row.anchorMax = new Vector2(1, 1);
        row.pivot = new Vector2(.5f, 1);
        row.sizeDelta = new Vector2(0, 42);
        rowObject.GetComponent<Image>().color = new Color(.13f, .085f, .052f, .96f);
        var outline = rowObject.GetComponent<Outline>();
        outline.effectColor = new Color(.65f, .43f, .16f, .32f);
        outline.effectDistance = new Vector2(1, -1);
        var rowLayout = rowObject.GetComponent<LayoutElement>();
        rowLayout.minHeight = 32;
        rowLayout.preferredWidth = 300;
        rowLayout.flexibleWidth = 1;

        var safeMessage = message.Replace("<", "‹").Replace(">", "›");
        var text = CreateText(rowObject.transform, $"<color=#D7AD5B>{sender}</color>\n<color=#F1E5C9>{safeMessage}</color>", 13, FontStyles.Normal, TextColor);
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        SetRect(text.rectTransform, new Vector2(10, -7), new Vector2(-20, -14), new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(1, 1));
        text.alignment = TextAlignmentOptions.TopLeft;
        text.richText = true;
        text.ForceMeshUpdate();
        rowLayout.preferredHeight = Mathf.Max(34, text.preferredHeight + 14);
        LayoutRebuilder.ForceRebuildLayoutImmediate(messageContent);
        Canvas.ForceUpdateCanvases();
        scrollRect.verticalNormalizedPosition = 0;

        if (!panel.activeSelf)
        {
            ShowToast(sender, message);
        }
    }

    private void SetPanelVisible(bool visible, bool animate)
    {
        if (panel == null) return;
        IsChatOpen = visible;
        SetLocalPlayerInputEnabled(visible);
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        fadeRoutine = StartCoroutine(FadePanel(visible, animate ? .16f : 0));
        if (visible && input != null) input.ActivateInputField();
    }

    private void SetLocalPlayerInputEnabled(bool blocked)
    {
        var player = NetworkPlayer.ChatInstance;
        if (player != null && player.IsOwner)
        {
            player.SetChatInputBlocked(blocked);
        }
    }

    private void CreateToast()
    {
        toast = new GameObject("IncomingChatToast", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(Outline));
        toast.transform.SetParent(transform, false);
        var rect = (RectTransform)toast.transform;
        SetRect(rect, new Vector2(18, 70), new Vector2(340, 42), new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0));
        toast.GetComponent<Image>().color = new Color(.08f, .055f, .035f, .96f);
        var outline = toast.GetComponent<Outline>();
        outline.effectColor = new Color(.84f, .58f, .22f, .7f);
        outline.effectDistance = new Vector2(1, -1);
        toastGroup = toast.GetComponent<CanvasGroup>();
        toastGroup.blocksRaycasts = true;
        toastGroup.interactable = true;
        toastText = CreateText(toast.transform, "", 14, FontStyles.Normal, TextColor);
        SetRect(toastText.rectTransform, new Vector2(12, 0), new Vector2(-24, 0), Vector2.zero, Vector2.one, new Vector2(0, .5f), new Vector2(1, .5f));
        toastText.alignment = TextAlignmentOptions.MidlineLeft;
        toast.SetActive(false);
    }

    private void ShowToast(string sender, string message)
    {
        if (toast == null || toastText == null) return;
        if (toastRoutine != null) StopCoroutine(toastRoutine);
        toastText.text = $"<color=#D7AD5B>{sender}</color>  {message.Replace("<", "‹").Replace(">", "›")}";
        toastText.richText = true;
        toastGroup.alpha = 1f;
        toast.SetActive(true);
        toastRoutine = StartCoroutine(HideToastAfterDelay());
    }

    private IEnumerator HideToastAfterDelay()
    {
        yield return new WaitForSecondsRealtime(3.5f);
        var elapsed = 0f;
        while (elapsed < .25f)
        {
            elapsed += Time.unscaledDeltaTime;
            toastGroup.alpha = 1f - elapsed / .25f;
            yield return null;
        }
        toast.SetActive(false);
    }

    private void SetMatchReady(bool ready)
    {
        matchReady = ready;
        if (openButton != null)
        {
            openButton.gameObject.SetActive(ready);
        }

        if (!ready && panel != null && panel.activeSelf)
        {
            SetPanelVisible(false, false);
        }
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
            IsChatOpen = false;
        }
    }

    private IEnumerator FadePanel(bool visible, float duration)
    {
        panel.SetActive(true);
        var start = panelGroup.alpha;
        var end = visible ? 1f : 0f;
        var elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            panelGroup.alpha = Mathf.Lerp(start, end, elapsed / duration);
            yield return null;
        }
        panelGroup.alpha = end;
        panel.SetActive(visible);
    }

    private static Button CreateButton(Transform parent, string name, string label, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        SetRect((RectTransform)go.transform, position, size, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0));
        var image = go.GetComponent<Image>();
        image.color = ButtonColor;
        var button = go.GetComponent<Button>();
        var colors = button.colors;
        colors.highlightedColor = new Color(.62f, .41f, .16f, 1f);
        colors.pressedColor = new Color(.30f, .17f, .06f, 1f);
        button.colors = colors;
        var text = CreateText(go.transform, label, 14, FontStyles.Bold, TextColor);
        SetRect(text.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.one, Vector2.zero, Vector2.one);
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        return button;
    }

    private static TMP_Text CreateText(Transform parent, string value, float size, FontStyles style, Color color)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.raycastTarget = false;
        return text;
    }

    private static void SetRect(RectTransform rect, Vector2 position, Vector2 size, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 _)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
