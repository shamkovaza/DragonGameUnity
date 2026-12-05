using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// Нижняя панель диалога + трекер «Доверие/квесты» в левом верхнем углу.
/// Канвас собирается рантаймом (сцены не содержат UI), поэтому DialogueUI
/// работает в любой сцене без ручной расстановки объектов.
///
/// Рисует узлы ядра <c>Assets/Scripts/Dialogue/</c> как <see cref="IDialogueView"/>
/// (DESIGN.md §5): текст реплики с typewriter, панель вариантов ответа, подсказка
/// ввода. Сам state machine живёт в <see cref="DialogueRunner"/> — здесь только
/// ввод и отрисовка.
///
/// Обратная совместимость (DESIGN.md §4): <see cref="Talk"/> сохраняет сигнатуру и
/// работает shim'ом поверх ядра — одноразовый <c>$inline</c>-скрипт из
/// <see cref="DScript.Inline"/>, а <c>done</c> исполняет <see cref="DialogueRunner.Close"/>.
/// </summary>
public class DialogueUI : MonoBehaviour, IDialogueView
{
    // ── стиль (DESIGN.md §5.3) ──────────────────────────────────────────────

    /// <summary>Цвет имени дракона-спикера (реакции: «Ты», «Последний дракон»).</summary>
    public const string DragonColorHex = "#B9D7FF";
    /// <summary>Цвет имени по умолчанию, когда у узла нет colorHex.</summary>
    public const string DefaultNameHex = "#FFBF59";
    /// <summary>Символов в секунду; подтверждающая клавиша дозаписывает узел целиком (§5.2).</summary>
    public const float TypeSpeed = 45f;

    const float PanelBaseH = 150f;   // высота панели без выборов
    const float PanelBottomY = 40f;  // отступ панели от нижнего края экрана
    const float BodyBaseH = 92f;     // высота тела реплики без выборов
    const float BodyTopY = -48f;     // верх body от верхнего края панели
    const float RowH = 28f;          // высота строки выбора
    const int RowFontSize = 19;
    const int MaxVisibleRows = 5;    // контейнер рассчитан на 5 строк, дальше — прокрутка курсором
    const float MinBodyH = 30f;      // ниже body не сжимаем
    const float MaxBodyH = 320f;     // потолок автовысоты для очень длинной реплики

    const string PromptLinear = "E — далее · ↑↓ выбор · Esc — закрыть";
    const string PromptChoices = "↑↓ — выбор · E — подтвердить";
    const string SelectedPrefix = "▶ ";
    const string UnselectedPrefix = "  ";

    // ── синглтон ────────────────────────────────────────────────────────────

    static DialogueUI I;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (I != null) return;
        var go = new GameObject("DialogueUI");
        DontDestroyOnLoad(go);
        go.AddComponent<DialogueUI>();
    }

    void Awake()
    {
        I = this;
        DialogueDatabase.FollowUpRequested += OnFollowUpRequested;
        DialogueDatabase.DefaultView = this;   // чужие Start(id) без view рисуются у нас
        Build();
    }

    void OnDestroy()
    {
        DialogueDatabase.FollowUpRequested -= OnFollowUpRequested;
        if (ReferenceEquals(DialogueDatabase.DefaultView, this)) DialogueDatabase.DefaultView = null;
        if (ReferenceEquals(I, this)) I = null;
    }

    // ── состояние ───────────────────────────────────────────────────────────

    Text nameText, bodyText, promptText, trackerText;
    GameObject panel;
    RectTransform panelRt, bodyRt, promptRt, choicesRoot;

    readonly List<RectTransform> rowRts = new List<RectTransform>();
    readonly List<Text> rowTexts = new List<Text>();
    int activeRows;                       // сколько строк выбора показано

    Color defaultNameColor, dragonNameColor, selectedColor, unselectedColor;

    DialogueRunner runner;        // прогон, который мы рисуем (null → панель закрыта)
    Action uiOnClosed;            // onClosed из TalkDialog/TalkScript
    DialogueNode renderedNode;    // узел, отрисованный сейчас (для ресинхронизации)
    int openFrame = -1;           // подавление эха: E, открывшее панель, не должно её же листать

    string fullText = string.Empty;
    float revealProgress;
    bool revealDone = true;

    readonly List<DialogueChoice> shownChoices = new List<DialogueChoice>();
    readonly List<string> followUps = new List<string>();   // RunOnCloseScript, ожидающие старта
    int selected, scrollOffset;

    float trackerTimer;

    // ── публичный API ───────────────────────────────────────────────────────

    /// <summary>Панель открыта (на это опираются PlayerInteract и DragonController).</summary>
    public static bool IsOpen => I != null && I.panel != null && I.panel.activeSelf;

    /// <summary>Кадр закрытия панели; в него PlayerInteract не должен открывать диалог заново
    /// (тот же E, что закрыл последнюю реплику, иначе мгновенно триггерит Interact NPC).</summary>
    public static int LastCloseFrame { get; private set; } = -1;

    /// <summary>Прогон на экране; null, когда панель закрыта.</summary>
    public static DialogueRunner ActiveRunner => I != null ? I.runner : null;

    /// <summary>
    /// Легаси-вход: список строк от одного спикера. Сигнатура не менялась (DESIGN.md §4):
    /// внутри — shim поверх ядра. <see cref="DScript.Inline"/> строит одноразовый скрипт
    /// <c>$inline</c> (noHistory, n0→n1→…→null) с <c>done</c> как RunOnCloseAction, то есть
    /// колбэк исполняет <see cref="DialogueRunner.Close"/> — ровно один раз, в том числе при
    /// ESC и при замене диалога другим.
    /// </summary>
    public static void Talk(string who, List<string> newLines, Action done = null)
    {
        if (newLines == null || newLines.Count == 0) return;   // как раньше: пусто → панель не мигает
        if (!EnsureInstance()) return;
        TalkDialog(DScript.Inline(who, newLines, done), null);
    }

    /// <summary>Основной вход: показать скрипт ядра. false — если ни один узел не прошёл условия.</summary>
    public static bool TalkDialog(DialogueScript script, Action onClosed = null)
    {
        if (script == null || !EnsureInstance()) return false;

        // openFrame ДО Start: Start() синхронно рисует первый узел, а Update() в этом же кадре
        // мог бы пройти позже и схлопать клавишу открытия как «листнуть дальше».
        I.openFrame = Time.frameCount;
        var r = DialogueDatabase.Start(script, I);
        if (r == null) return false;          // панель не открывалась (условия не прошли)
        I.runner = r;
        I.uiOnClosed = onClosed;
        return true;
    }

    /// <summary>Открыть скрипт из реестра по id (вход для мигрированных NPC).</summary>
    public static bool TalkScript(string scriptId, Action onClosed = null)
    {
        var s = DialogueDatabase.Get(scriptId);
        return s != null && TalkDialog(s, onClosed);
    }

    /// <summary>Подсказка над панелью («[E] Поговорить…»). Вне диалога пишет PlayerInteract;
    /// во время диалога подсказкой владеет DialogueUI, поэтому вызовы игнорируются.</summary>
    public static void SetPrompt(string s)
    {
        if (I == null || I.promptText == null || IsOpen) return;
        I.promptText.text = s;
    }

    /// <summary>Создать инстанс, если bootstrap сцены его пропустил (домен-релоад без play, additive-загрузки).</summary>
    static bool EnsureInstance()
    {
        if (I != null && I.panel != null) return true;
        var go = new GameObject("DialogueUI");
        DontDestroyOnLoad(go);
        go.AddComponent<DialogueUI>();
        return I != null && I.panel != null;
    }

    // ── построение канваса ──────────────────────────────────────────────────

    void Build()
    {
        var cv = gameObject.AddComponent<Canvas>();
        cv.renderMode = RenderMode.ScreenSpaceOverlay;
        cv.sortingOrder = 10;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);

        defaultNameColor = ParseColor(DefaultNameHex, Color.white);
        dragonNameColor = ParseColor(DragonColorHex, Color.white);
        selectedColor = ParseColor("#ffe9c9", Color.white);
        unselectedColor = ParseColor("#c9cfdd", Color.white);

        panelRt = Rect(transform, "panel", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0),
            new Vector2(0, PanelBottomY), new Vector2(1000, PanelBaseH));
        panel = panelRt.gameObject;
        var img = panelRt.gameObject.AddComponent<Image>();
        img.color = new Color(.05f, .04f, .08f, .82f);
        img.raycastTarget = false;

        // Дочерние тексты якорятся к ВЕРХНЕМУ краю панели: смещения -14/-48 заданы от него.
        var nt = Rect(panelRt, "name", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
            new Vector2(20, -14), new Vector2(600, 30));
        nameText = AddText(nt, 22, defaultNameColor, TextAnchor.UpperLeft, true);

        bodyRt = Rect(panelRt, "body", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
            new Vector2(20, BodyTopY), new Vector2(960, BodyBaseH));
        bodyText = AddText(bodyRt, 20, Color.white, TextAnchor.UpperLeft, false);

        choicesRoot = Rect(panelRt, "choices", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0),
            new Vector2(0, 12), new Vector2(960, 0));
        choicesRoot.gameObject.SetActive(false);

        var pt = Rect(transform, "prompt", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0),
            new Vector2(0, PanelBottomY + PanelBaseH + 15), new Vector2(1400, 34));
        promptText = AddText(pt, 20, new Color(.95f, .95f, .65f), TextAnchor.MiddleCenter, false);
        promptRt = pt;

        var tt = Rect(transform, "tracker", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
            new Vector2(24, -24), new Vector2(780, 320));
        trackerText = AddText(tt, 17, new Color(.92f, .88f, .8f), TextAnchor.UpperLeft, false);

        panel.SetActive(false);
    }

    static RectTransform Rect(Transform parent, string n, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        return rt;
    }

    static Text AddText(RectTransform rt, int fs, Color c, TextAnchor a, bool bold)
    {
        var t = rt.gameObject.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = fs; t.color = c; t.alignment = a; t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static Color ParseColor(string hex, Color fallback)
        => !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;

    // ── IDialogueView: ядро вызывает это синхронно внутри Start/Next/Choose/Close ──

    /// <summary>Узел стал текущим: typewriter с нуля, имя/цвет спикера, прошлые выборы скрыты.</summary>
    public void ShowNode(DialogueNode node, DialogueScript script)
    {
        if (node == null) return;
        renderedNode = node;

        fullText = node.text ?? string.Empty;
        revealProgress = 0f;
        revealDone = fullText.Length == 0;
        bodyText.text = revealDone ? fullText : string.Empty;

        var sp = string.IsNullOrEmpty(node.speaker) ? (script == null ? null : script.defaultSpeaker) : node.speaker;
        nameText.text = sp ?? string.Empty;
        nameText.color = NodeColor(node, sp);

        shownChoices.Clear();
        selected = 0; scrollOffset = 0;
        HideRows();
        LayoutPanel(0);

        promptText.text = PromptLinear;
        panel.SetActive(true);
    }

    /// <summary>Видимые выборы узла (пусто = линейный режим). Покажется только после дозаписи текста (§5.2).</summary>
    public void ShowChoices(DialogueNode node, IReadOnlyList<DialogueChoice> visibleChoices)
    {
        shownChoices.Clear();
        if (visibleChoices != null)
            for (int i = 0; i < visibleChoices.Count; i++)
                if (visibleChoices[i] != null) shownChoices.Add(visibleChoices[i]);
        selected = 0; scrollOffset = 0;

        if (shownChoices.Count == 0) { HideRows(); LayoutPanel(0); return; }
        if (revealDone) ShowRows();
        else HideRows();
    }

    /// <summary>Цепочка дошла до next == null. Панель закрывает ввод-цикл (Advance/Confirm), не здесь:
    /// §8 — финализация (RunOnClose-очередь) живёт только в runner.Close().</summary>
    public void OnScriptFinished(DialogueScript script) { }

    /// <summary>Прогон закрыли извне (например DialogueDatabase.Start подменил его, §4 п.3).
    /// Снимаем своё состояние и зовём onClosed, но панель НЕ трогаем: вложенный RunOnClose-колбэк
    /// мог успеть открыть следующий диалог.</summary>
    public void OnScriptClosed(DialogueScript script)
    {
        var r = runner;
        if (r == null || !ReferenceEquals(r.Script, script) || !r.Closed) return;
        var cb = uiOnClosed;
        runner = null;
        uiOnClosed = null;
        ResetRenderState();
        cb?.Invoke();
    }

    // ── цикл обновления ─────────────────────────────────────────────────────

    void Update()
    {
        if (runner == null) AdoptForeignRun();

        if (runner != null)
        {
            TickTypewriter();
            HandleInput();       // может закрыть панель (и через chained Talk — сразу открыть следующую)
            if (runner != null) promptText.text = ChoiceMode ? PromptChoices : PromptLinear;
        }

        if (runner == null) DrainFollowUps();

        trackerTimer -= Time.unscaledDeltaTime;
        if (trackerTimer <= 0f) { trackerTimer = 0.25f; trackerText.text = BuildTracker(); }
    }

    /// <summary>Ядро могло запустить скрипт само (Start(id) без нашего TalkDialog).
    /// Подхватываем такой прогон, иначе панель повиснет без управления; законченный — финализируем.</summary>
    void AdoptForeignRun()
    {
        var r = DialogueDatabase.ActiveRunner;
        if (r != null && !r.Closed)
        {
            if (!r.Finished)
            {
                runner = r;
                uiOnClosed = null;
                if (renderedNode != r.Current)          // наши колбэки пропущены (другой view) — перерисуем
                {
                    ShowNode(r.Current, r.Script);
                    ShowChoices(r.Current, r.VisibleChoices);
                }
                if (!panel.activeSelf)
                {
                    openFrame = Time.frameCount;
                    panel.SetActive(true);
                }
                return;
            }
            r.Close();   // Finished, но не закрыт: обязателен слив RunOnClose-очереди (§8)
        }

        if (panel.activeSelf)
        {
            panel.SetActive(false);
            LastCloseFrame = Time.frameCount;
            promptText.text = string.Empty;
            ResetRenderState();
        }
    }

    /// <summary>Линейный режим = нет видимых выборов; режим выборов = они есть И текст допечатан.</summary>
    bool ChoiceMode => shownChoices.Count > 0 && revealDone;

    void HandleInput()
    {
        if (Time.frameCount == openFrame) return;   // эхо клавиши, открывшей панель

        var kb = Keyboard.current;
        var ms = Mouse.current;
        if (kb == null && ms == null) return;

        if (kb != null && kb.escapeKey.wasPressedThisFrame) { ClosePanel(); return; }

        bool confirm = kb != null &&
                       (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame);
        bool click = ms != null && ms.leftButton.wasPressedThisFrame;

        if (ChoiceMode)
        {
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame) { MoveCursor(-1); return; }
                if (kb.downArrowKey.wasPressedThisFrame) { MoveCursor(1); return; }
                int digit = DigitPressed(kb);
                if (digit > 0)
                {
                    if (digit <= shownChoices.Count) { SelectIndex(digit - 1); Confirm(); }
                    return;
                }
            }
            if (click)
            {
                int hit = RowUnderMouse(ms);
                if (hit >= 0) { SelectIndex(scrollOffset + hit); Confirm(); }
                return;                        // клик мимо строк в режиме выборов не листает диалог
            }
            if (confirm) Confirm();
            return;
        }

        if (!confirm && !click) return;
        if (!revealDone) { RevealNow(); return; }   // первая клавиша — дозапись узла, потом уже переход
        Advance();
    }

    /// <summary>Подтверждающая клавиша/клик в линейном режиме: следующий узел или закрытие.</summary>
    void Advance()
    {
        var r = runner;
        if (r == null) { ClosePanel(); return; }
        if (r.Finished || !r.Next()) ClosePanel();   // Next() на finished ничего не делает → закрываемся
    }

    /// <summary>Подтверждение выбранного варианта: эффекты и переход исполняет ядро.</summary>
    void Confirm()
    {
        var r = runner;
        if (r == null || r.Finished) { ClosePanel(); return; }
        if (selected < 0 || selected >= shownChoices.Count) return;
        r.Choose(selected);
        if (r.Finished) ClosePanel();
    }

    void MoveCursor(int d)
    {
        int n = shownChoices.Count;
        if (n == 0) return;
        selected = (selected + d + n) % n;             // wrap-around (§5.2)
        ClampScroll();
        RenderRows();
    }

    void SelectIndex(int i)
    {
        if (i < 0 || i >= shownChoices.Count) return;
        selected = i;
        ClampScroll();
        RenderRows();
    }

    /// <summary>Держим курсор в окне из MaxVisibleRows строк (прокрутки мышью нет).</summary>
    void ClampScroll()
    {
        int n = shownChoices.Count;
        if (n <= MaxVisibleRows) { scrollOffset = 0; return; }
        if (selected < scrollOffset) scrollOffset = selected;
        else if (selected >= scrollOffset + MaxVisibleRows) scrollOffset = selected - MaxVisibleRows + 1;
    }

    static int DigitPressed(Keyboard kb)
    {
        if (kb.digit1Key.wasPressedThisFrame) return 1;
        if (kb.digit2Key.wasPressedThisFrame) return 2;
        if (kb.digit3Key.wasPressedThisFrame) return 3;
        if (kb.digit4Key.wasPressedThisFrame) return 4;
        if (kb.digit5Key.wasPressedThisFrame) return 5;
        if (kb.digit6Key.wasPressedThisFrame) return 6;
        if (kb.digit7Key.wasPressedThisFrame) return 7;
        if (kb.digit8Key.wasPressedThisFrame) return 8;
        if (kb.digit9Key.wasPressedThisFrame) return 9;
        return 0;
    }

    /// <summary>Ручной хит-тест строк выбора — GraphicRaycaster/EventSystem не заводим (§5.3).</summary>
    int RowUnderMouse(Mouse ms)
    {
        if (ms == null || activeRows == 0) return -1;
        var p = ms.position.ReadValue();
        for (int i = 0; i < activeRows; i++)
            if (rowRts[i] != null && RectTransformUtility.RectangleContainsScreenPoint(rowRts[i], p, null))
                return i;
        return -1;
    }

    // ── typewriter ──────────────────────────────────────────────────────────

    void TickTypewriter()
    {
        if (revealDone) return;
        revealProgress += TypeSpeed * Time.unscaledDeltaTime;
        int n = Mathf.Min((int)revealProgress, fullText.Length);
        bodyText.text = n <= 0 ? string.Empty : fullText.Substring(0, n);
        if (n >= fullText.Length) RevealNow();
    }

    /// <summary>Полная дозапись узла; после неё показываются выборы (§5.2).</summary>
    void RevealNow()
    {
        if (revealDone) return;
        revealProgress = fullText.Length;
        revealDone = true;
        bodyText.text = fullText;
        if (shownChoices.Count > 0) ShowRows();
        else LayoutPanel(0);
    }

    // ── строки выборов ──────────────────────────────────────────────────────

    void ShowRows()
    {
        RenderRows();
        LayoutPanel(shownChoices.Count);
    }

    void RenderRows()
    {
        int rows = Mathf.Min(shownChoices.Count, MaxVisibleRows);
        for (int i = 0; i < rows; i++)
        {
            var rt = EnsureRow(i);
            int idx = scrollOffset + i;
            bool sel = idx == selected;
            rt.gameObject.SetActive(true);
            rowTexts[i].text = (sel ? SelectedPrefix : UnselectedPrefix) + shownChoices[idx].text;
            rowTexts[i].color = sel ? selectedColor : unselectedColor;
        }
        for (int i = rows; i < rowRts.Count; i++)
            if (rowRts[i] != null) rowRts[i].gameObject.SetActive(false);

        activeRows = rows;
        choicesRoot.gameObject.SetActive(rows > 0);
    }

    RectTransform EnsureRow(int i)
    {
        if (i < rowRts.Count && rowRts[i] != null) return rowRts[i];
        while (rowRts.Count <= i)
        {
            var rt = Rect(choicesRoot, "row" + rowRts.Count, new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(0, 1), new Vector2(0, -RowH * rowRts.Count), new Vector2(960, RowH));
            rowTexts.Add(AddText(rt, RowFontSize, unselectedColor, TextAnchor.MiddleLeft, false));
            rowRts.Add(rt);
        }
        return rowRts[i];
    }

    void HideRows()
    {
        for (int i = 0; i < rowRts.Count; i++)
            if (rowRts[i] != null) rowRts[i].gameObject.SetActive(false);
        activeRows = 0;
        if (choicesRoot != null) choicesRoot.gameObject.SetActive(false);
    }

    /// <summary>
    /// Адаптивная панель (§5.3): с N выборами высота = 150 + 28*N, body сжимается на ту же
    /// величину (не ниже MinBodyH); если реплика длиннее отведённого окна — панель растёт.
    /// Чистая арифметика sizeDelta, LayoutGroup не нужен.
    /// </summary>
    void LayoutPanel(int choiceCount)
    {
        int rows = Mathf.Clamp(choiceCount, 0, MaxVisibleRows);
        float rowsH = RowH * rows;

        float bodyH = Mathf.Max(BodyBaseH - rowsH, MinBodyH);
        float measured = MeasureBody(fullText);
        if (measured > bodyH) bodyH = Mathf.Min(measured, MaxBodyH);

        float panelH = PanelBaseH + rowsH + Mathf.Max(0f, bodyH - BodyBaseH);
        panelRt.sizeDelta = new Vector2(panelRt.sizeDelta.x, panelH);
        bodyRt.sizeDelta = new Vector2(bodyRt.sizeDelta.x, bodyH);
        choicesRoot.sizeDelta = new Vector2(choicesRoot.sizeDelta.x, rowsH);
        promptRt.anchoredPosition = new Vector2(promptRt.anchoredPosition.x, PanelBottomY + panelH + 15);
    }

    /// <summary>Высота, которую текст займёт целиком (переустановка строки — только ради замера,
    /// чтобы ширина переноса считалась по итоговому размеру окна).</summary>
    float MeasureBody(string s)
    {
        if (bodyText == null) return 0f;
        var prev = bodyText.text;
        bodyText.text = s ?? string.Empty;
        float h = bodyText.preferredHeight;
        bodyText.text = prev;
        return h;
    }

    Color NodeColor(DialogueNode node, string speaker)
    {
        if (!string.IsNullOrEmpty(node.colorHex)) return ParseColor(node.colorHex, defaultNameColor);
        return IsDragonSpeaker(speaker) ? dragonNameColor : defaultNameColor;
    }

    /// <summary>Дракон — это игрок: его спикеров красим «драконьим» цветом без явного colorHex.</summary>
    static bool IsDragonSpeaker(string s) => s == "Ты" || s == "Последний дракон";

    // ── закрытие / продолжения ──────────────────────────────────────────────

    void ClosePanel()
    {
        var r = runner;
        var cb = uiOnClosed;
        runner = null;
        uiOnClosed = null;
        ResetRenderState();

        if (panel != null && panel.activeSelf) panel.SetActive(false);
        LastCloseFrame = Time.frameCount;
        if (promptText != null) promptText.text = string.Empty;

        if (r != null) r.Close();   // RunOnClose-эффекты (в т.ч. done из Talk) — в очереди и порядке ядра
        cb?.Invoke();
    }

    void ResetRenderState()
    {
        fullText = string.Empty;
        revealProgress = 0f;
        revealDone = true;
        renderedNode = null;
        if (bodyText != null) bodyText.text = string.Empty;
        if (nameText != null) nameText.text = string.Empty;
        shownChoices.Clear();
        selected = 0; scrollOffset = 0;
        HideRows();
        LayoutPanel(0);
    }

    static void OnFollowUpRequested(string id)
    {
        if (I == null || string.IsNullOrEmpty(id)) return;
        I.followUps.Add(id);
        DialogueDatabase.ClearFollowUps();   // очередь теперь наша — ядро её больше не видит
    }

    /// <summary>RunOnCloseScript стартует, только когда открыто нечего (стека диалогов нет, §4 п.3).</summary>
    void DrainFollowUps()
    {
        while (runner == null && followUps.Count > 0)
        {
            var id = followUps[0];
            followUps.RemoveAt(0);
            if (TalkScript(id)) return;
        }
    }

    // ── трекер (смысл не менялся) ───────────────────────────────────────────

    static string BuildTracker()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("<color=#ffbf6e>Доверие:</color> ").Append(TrustSystem.Trust)
          .Append(" — ").AppendLine(TrustSystem.TierName);
        foreach (var id in QuestSystem.Ids)
        {
            var st = QuestSystem.State(id);
            if (st == QState.Active)
                sb.Append("<color=#9fd0ff>◈ ").Append(QuestSystem.Title(id)).Append("</color> (")
                  .Append(QuestSystem.Progress(id)).Append('/').Append(QuestSystem.Target(id)).Append(")\n  ")
                  .Append(QuestSystem.Hint(id)).AppendLine();
            else if (st == QState.Done)
                sb.AppendLine("<color=#8b8b8b>✔ " + QuestSystem.Title(id) + "</color>");
        }
        return sb.ToString();
    }
}
