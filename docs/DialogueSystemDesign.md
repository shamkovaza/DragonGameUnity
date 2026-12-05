# DialogueSystemDesign — узловая диалоговая система (Chapter 1)

> Статус: спецификация для реализации. Имена типов/полей/методов ниже — **окончательные**: core-dev и ui-dev пишут код строго по ним.
> Цели: уйти от захардкоженных `List<string>` в Elder/Villager/Ashwarden/Altar/IntroTrigger; добавить выборы (невербальные реакции дракона), условия, эффекты, флаги, одноразовые/повторные реплики — **без** создания .asset через редактор и **без** слома существующего `DialogueUI.Talk`.

Прочитанные источники (текущее поведение, которое сохраняем): [DialogueUI.cs](../Assets/Scripts/DialogueUI.cs), [Elder.cs](../Assets/Scripts/Elder.cs), [Villager.cs](../Assets/Scripts/Villager.cs), [Ashwarden.cs](../Assets/Scripts/Ashwarden.cs), [Altar.cs](../Assets/Scripts/Altar.cs), [IntroTrigger.cs](../Assets/Scripts/IntroTrigger.cs), [TrustSystem.cs](../Assets/Scripts/TrustSystem.cs), [QuestSystem.cs](../Assets/Scripts/QuestSystem.cs), [Interactable.cs](../Assets/Scripts/Interactable.cs), [PlayerInteract.cs](../Assets/Scripts/PlayerInteract.cs), [DragonController.cs](../Assets/Scripts/DragonController.cs).

---

## 0. Общий контур и размещение файлов

Новая система живёт в глобальном namespace (как весь проект — без namespace'ов), папка `Assets/Scripts/Dialogue/`:

```
Assets/Scripts/Dialogue/
  DialogueData.cs          // DialogueScript, DialogueNode, DialogueChoice, DialogueCondition, DialogueEffect, DialogueFlags, enum'ы
  DialogueConditions.cs    // статический evaluator условий
  DialogueEffects.cs       // статический applier эффектов
  DialogueBuilder.cs       // fluent-билдер: DScript, DNode, DChoice
  DialogueDatabase.cs      // реестр скриптов (код + JSON-оверрайд из Resources)
  DialogueRunner.cs        // state machine одного прогона скрипта
  Dialogues/
    ElderDialogues.cs      // public static DialogueScript Build()
    VillagerDialogues.cs
    AshwardenDialogues.cs
    AltarDialogues.cs
    IntroDialogues.cs
Resources/Dialogues/       // опциональные .json-оверрайды (запасной путь), пока пусто
docs/DialogueSystemDesign.md  // этот файл
```

Поток: NPC (`Elder.Interact` и т.п.) → `DialogueUI.TalkScript("elder.main")` → `DialogueDatabase.Get(id)` → `new DialogueRunner(script)` → `runner.Start()` → UI рисует узел; ввод в `DialogueUI.Update()` дёргает `runner.Next()/Choose()/Close()`.

Unity-версии/пакеты: UGUI 2.6, Input System 1.20 (`Keyboard.current`/`Mouse.current`, как сейчас), `JsonUtility` (модуль jsonserialize есть). Никаких новых зависимостей.

---

## 1. Модель данных (все типы — `[Serializable]`, глобальный namespace)

### 1.1 DialogueScript

```csharp
[Serializable]
public sealed class DialogueScript
{
    public string id;                 // "elder.main", "mila.flee", "altar.awaken.pond", ...
    public string defaultSpeaker;     // реплики наследуют его, если node.speaker == null
    public bool noHistory;            // true → не трогать счётчики seen (использует shim Talk)
    public List<DialogueNode> nodes = new List<DialogueNode>();

    public DialogueNode Get(string nodeId);   // linear search по nodes; null если нет
}
```

Правила выбора стартового узла (entry resolution):
- Стартовый узел = **первый в порядке объявления** узел, у которого все `conditions` истинны (см. §2). Отдельного `entryId` нет — порядок в списке и есть приоритет («первая встреча → повтор → после событий → catch-all последним»).
- Если ни один узел не прошёл — скрипт не запускается (`Start()` → false, панель не открывается).
- Каждый мигрируемый скрипт **обязан** заканчиваться catch-all узлом без условий (§7).

### 1.2 DialogueNode

```csharp
[Serializable]
public sealed class DialogueNode
{
    public string id;                                  // уникален внутри скрипта
    public string speaker;                             // null → script.defaultSpeaker
    public string text;                                // текст реплики (русский, см. §6)
    public string portrait;                            // ЗАРЕЗЕРВИРОВАНО, UI v1 не рисует; null
    public string colorHex;                            // "#RRGGBB" имени/спикера; null → дефолт NPC (#FFBF59)
    public List<DialogueCondition> conditions = new List<DialogueCondition>(); // видимость узла
    public List<DialogueEffect> onEnter = new List<DialogueEffect>();          // эффекты на входе
    public string next;                                // id следующего узла | null = конец
    public List<DialogueChoice> choices = new List<DialogueChoice>();          // пусто = линейная реплика
}
```

Семантика входа в узел (точно, по шагам — `EnterNode`):
1. проверить `conditions` (см. §2, с snapshot'ом seen на момент открытия скрипта);
2. инкремент счётчика повторов узла: `DialogueFlags.BumpCounter("rep." + script.id + "." + node.id)`;
3. применить все `onEnter`-эффекты (`DialogueEffects.Apply`, см. §3); отложенные `RunOnClose*` — не выполняются, а ставятся в очередь runner'а;
4. показать в UI (typewriter, §5).

Линейное листание (`next`): из текущего узла идём по цепочке `next`; узел, чьи `conditions` не прошли, **прозрачен** — пропускаем и идём к его `next` (его `onEnter` не применяется). Дошли до `next == null` или до конца цепочки — скрипт закончился.

Ветка с выборами: если у узла `choices.Count > 0` и хотя бы один выбор видим — листание `next` игнорируется, UI ждёт выбора (`next` у такого узла обычно null). Если все выборы скрыты условиями — узел ведёт себя как линейный (листается в `next`).

### 1.3 DialogueChoice

```csharp
[Serializable]
public sealed class DialogueChoice
{
    public string text;                                // «Промолчать», «Рыкнуть»... (инфинитив, без точки)
    public string next;                                // id узла после выбора | null = конец скрипта
    public List<DialogueCondition> conditions = new List<DialogueCondition>(); // не прошёл → выбор СКРЫТ
    public List<DialogueEffect> effects = new List<DialogueEffect>();          // применяются при подтверждении
}
```

### 1.4 Персистентные ключи (PlayerPrefs, единая точка — `DialogueFlags`)

| Ключ | Тип | Смысл |
|---|---|---|
| `seen.<scriptId>` | int | сколько раз скрипт **открывался** (счётчик растёт при успешном `Start()`; условия внутри этого прогона видят значение ДО инкремента) |
| `rep.<scriptId>.<nodeId>` | int | сколько раз узел был показан |
| `flag.<name>` | int 0/1 | булев флаг мира |
| `q.<questId>.state`, `q.<questId>.p` | int | существующие ключи QuestSystem — не трогаем |
| `trust.duskfen` | int | существующий ключ TrustSystem — не трогаем |
| `q.know.ashwarden` | int | легаси; мигрирует в `flag.kess_known` (см. §3.4) |

```csharp
public static class DialogueFlags
{
    public const string FlagPrefix = "flag.";
    public const string SeenPrefix = "seen.";
    public const string CounterPrefix = "rep.";

    public static bool GetFlag(string name);                 // "flag."+name != 0
    public static void SetFlag(string name, bool value = true);
    public static int Seen(string scriptId);
    public static int BumpSeen(string scriptId);             // возвращает значение ДО инкремента
    public static int Counter(string key);                   // полный ключ, напр. "rep.elder.main.n_intro"
    public static int BumpCounter(string key, int n = 1);
    public static void ResetAll();                           // удаляет flag.*/seen.*/rep.* (debug)
}
```

Все методы делают `PlayerPrefs.Save()` только при фактической записи (как сейчас в TrustSystem/QuestSystem).

### 1.5 Data-driven без редактора: билдер + JSON-запасной путь

Источник истины №1 — **код**: каждый скрипт строится fluent-билдером (§1.6) в `Assets/Scripts/Dialogue/Dialogues/*.cs` и регистрируется в `DialogueDatabase.RegisterBuiltins()` **явным списком** (без рефлексии).

Источник истины №2 (запасной путь, «поправить контент без рекомпиляции»): если в `Resources/Dialogues/<scriptId>.json` лежит `TextAsset`, он **переопределяет** одноимённый кодовый скрипт. Модель данных специально плоская (`List` + строковые id вместо `Dictionary`), поэтому `JsonUtility` сериализует её без ручного парсера.

Ограничения JSON-пути (документируем в коде комментарием):
- делегаты не сериализуются: `RunOnCloseAction`, `Callback`-эффекты и `If(...)`-предикаты теряются → поле `ignoredCodeOnly` не заводим, просто `Debug.LogWarning($"[Dialogue] '{scriptId}': effect/condition kind {kind} ignored in JSON")` при пропуске;
- поля enum'ов в JSON — строки имён (`"TrustInRange"`) — JsonUtility это поддерживает.

Пример `Resources/Dialogues/elder.catchall.json` (иллюстрация формата):

```json
{
  "id": "elder.catchall",
  "defaultSpeaker": "Старейшина Борин",
  "noHistory": false,
  "nodes": [
    {
      "id": "n_idle",
      "text": "Опять ты, дракон. Садись у огня — рассказывать мне больше нечего.",
      "colorHex": null,
      "conditions": [],
      "onEnter": [],
      "next": null,
      "choices": []
    }
  ]
}
```

### 1.6 Fluent-билдер (API фиксируется; реализует core-dev)

```csharp
public sealed class DScript
{
    public DScript(string id, string defaultSpeaker = null);
    public DScript NoHistory();                                  // ставит noHistory
    public DNode Node(string nodeId, string text = null, string speaker = null); // добавляет узел в конец
    public DialogueScript Build();      // seal; бросает InvalidOperationException на дубли id узлов / висящие next
}

public sealed class DNode
{
    public string Id { get; }
    public DNode Color(string hex);
    public DNode Portrait(string path);
    // — условия (И между собой; min включительно, max исключительно) —
    public DNode IfTrust(int minIncl, int maxExcl = int.MaxValue);
    public DNode IfQuest(string questId, QState state, bool negate = false);
    public DNode IfFlag(string flag, bool shouldBeSet = true);
    public DNode IfSeen(int minIncl, int maxExcl = int.MaxValue);   // seen на момент ОТКРЫТИЯ скрипта
    public DNode IfRep(string nodeId, int minIncl, int maxExcl = int.MaxValue); // счётчик показов этого узла
    public DNode If(System.Func<bool> predicate);                   // код-only, JSON игнорирует
    public DNode IfFirstVisit();                                    // сахар: IfSeen(0, 1) — скрипт ещё не открывался
    public DNode IfSeenAtLeast(int times);                          // сахар: IfSeen(times) — открывался >= times раз
    // — эффекты на вход —
    public DNode Trust(int delta, string reason);
    public DNode Flag(string flag, bool value = true);
    public DNode QuestAvailable(string questId);
    public DNode QuestStart(string questId);
    public DNode QuestProgress(string questId, int n = 1);
    public DNode OnEnter(System.Action callback);                   // звук/анимация, код-only
    public DNode OnClose(System.Action callback);                   // ← замена текущего after = () => ...
    public DNode OnCloseScript(string scriptId);                    // продолжение-скрипт после закрытия
    // — переходы —
    public DNode Then(string nextId);
    public DNode End();                                             // next = null
    public DChoice Choice(string text, string nextId = null);       // добавляет выбор в этот узел
}

public sealed class DChoice
{
    // тот же набор If*/Trust/Flag/Quest*, что у DNode (эффекты — на подтверждение выбора)
    public DChoice IfTrust(int minIncl, int maxExcl = int.MaxValue);
    public DChoice IfFlag(string flag, bool shouldBeSet = true);
    public DChoice Trust(int delta, string reason);
    public DChoice Flag(string flag, bool value = true);
    public DChoice Then(string nextId);
    public DChoice End();
}
```

Канонический пример (фрагмент `elder.main`, перенос текущего Elder.cs + реакция):

```csharp
public static class ElderDialogues
{
    public static DialogueScript Build()
    {
        var s = new DScript("elder.main", "Старейшина Борин");

        s.Node("n_first", "...Значит, легенды правдивы. Садись там, где падает свет, и не двигайся.")
         .IfTrust(0, 20).IfFirstVisit()
         .Flag("spoke_elder_once")
         .Trust(3, "старейшина не прогнал тебя");

        var n = s.Node("n_sit", "Старик придвигает миску ближе. Понимает — или делает вид.")
         .IfTrust(0, 20).IfSeenAtLeast(1);
        n.Choice("Медленно лечь у огня").Trust(3, "сел, где указано").Flag("elder_sat").Then(null);
        n.Choice("Рыкнуть в ответ").Trust(-4, "старик вздрогнул, но не отшатнулся").Flag("elder_defied").End();
        n.Choice("Отвернуться").Trust(-1).End();

        // ... остальные ветки — см. §7
        return s.Build();
    }
}
```

(Опечатки в id переходов ловит `Build()`: `next`/`choice.next`, не найденные в скрипте, → `InvalidOperationException` на старте — падает рано и громко, не в рантайме.)

---

## 2. Система условий

```csharp
public enum CondKind { Always, TrustInRange, QuestState, Flag, SeenCount, RepeatCount, Callback }

[Serializable]
public sealed class DialogueCondition
{
    public CondKind kind;
    public string key;          // QuestState: questId | Flag: имя флага (без префикса) | RepeatCount: полный ключ "rep.<sid>.<nid>" | SeenCount/Trust: null
    public int min;             // Trust/Seen/Repeat: нижняя граница (включительно)
    public int max;             // верхняя граница (исключительно); int.MaxValue = ∞
    public QState questState;   // только для QuestState
    public bool negate;         // инвертировать результат
    [System.NonSerialized] public System.Func<bool> check; // только Callback
}

public static class DialogueConditions
{
    // seenSnapshot — значение seen.<script.id> на момент Start() (до BumpSeen)
    public static bool Pass(DialogueCondition c, int seenSnapshot);
    public static bool AllPass(List<DialogueCondition> list, int seenSnapshot);
}
```

Семантика kind:

| kind | Истина, когда |
|---|---|
| `Always` | всегда (пустой список условий = Always) |
| `TrustInRange` | `min <= TrustSystem.Trust < max` |
| `QuestState` | `QuestSystem.State(key) == questState` (с `negate` — неравенство). Для «квест не пройден» удобно `negate:true` на `Done` |
| `Flag` | `DialogueFlags.GetFlag(key) == !negate` (negate=false → «флаг стоит») |
| `SeenCount` | `min <= seenSnapshot < max` |
| `RepeatCount` | `min <= DialogueFlags.Counter(key) < max` (значение ДО инкремента текущего входа) |
| `Callback` | `check()` (только код) |

Типовые паттерны:
- **первая встреча**: `.IfSeen(0, 1)`; **повтор**: `.IfSeen(1)` (т.е. min=1, max=∞);
- **после событий**: `.IfQuest("fireflies", QState.Done).IfFlag("spoke_elder_once")`;
- **диапазон доверия** переносит текущие if/else один-в-один: `t < 20` → `.IfTrust(0, 20)`; `t >= 50` → `.IfTrust(50)`.

---

## 3. Система эффектов

```csharp
public enum EffectKind
{
    AddTrust,           // key→s: reason, i: delta
    SetFlag,            // s: имя флага, i: 0/1
    QuestSetAvailable,  // s: questId
    QuestStart,         // s: questId
    QuestAddProgress,   // s: questId, i: n (дефолт 1)
    RunOnCloseAction,   // action (код-only): выполнить при закрытии скрипта
    RunOnCloseScript,   // s: scriptId (JSON-able): запустить скрипт после закрытия текущего
    Callback,           // action (код-only): выполнить немедленно (звук/анимация)
}

[Serializable]
public sealed class DialogueEffect
{
    public EffectKind kind;
    public string s;    // questId / flagName / reason / scriptId
    public int i;       // delta / n / flag value
    [System.NonSerialized] public System.Action action; // Callback, RunOnCloseAction
}

public static class DialogueEffects
{
    // deferSink: null → применять сразу; иначе RunOnClose*-эффекты кладутся в очередь sink,
    // остальные применяются сразу.
    public static void Apply(DialogueEffect e, System.Action<DeferredEffect> deferSink = null);
    public static void ApplyAll(List<DialogueEffect> list, System.Action<DeferredEffect> deferSink = null);
}
```

`DeferredEffect` — маленький `[Serializable] struct` в `DialogueEffects.cs` (глобальный namespace, НЕ System.DeferredEffect): `{ public EffectKind kind; public string s; public System.Action action; }`.

Соответствие текущему коду (важно для совместимости):
- `TrustSystem.Add(delta, reason)` → `AddTrust` (клампы 0..100 делает TrustSystem — не дублируем).
- «`after = () => { TrustSystem.Add(...); QuestSystem.SetAvailable/Start(...); }`» (Elder/Villager) → эффекты `QuestSetAvailable` + `QuestStart` + `Trust` с **`RunOnCloseAction`**-семантикой, если нужна именно отложенность. **Правило переноса**: все существующие `after`-колбэки мигрируют как `.OnClose(...)`-комбинация или, лучше, как дефолтные onEnter-эффекты узла — см. §7 (там решено по каждому NPC).
- Эффекты применяются на **входе узла** (`onEnter`) и на **подтверждении выбора** (`DialogueChoice.effects`); `RunOnClose*` исполняет `DialogueRunner.Close()` строго в порядке постановки в очередь.

### 3.4 Мост легаси-флага

В `DialogueDatabase.Boot()` (до регистрации — без разницы, важно «до первого диалога»):

```csharp
if (PlayerPrefs.GetInt("q.know.ashwarden", 0) == 1 && !DialogueFlags.GetFlag("kess_known"))
    DialogueFlags.SetFlag("kess_known");
```

Старый ключ не удаляем (других читателей нет, но удаление не нужно).

---

## 4. Обратная совместимость: `Talk` остаётся shim'ом

```csharp
// DialogueUI.cs — сигнатура НЕ меняется, вызовы Elder/Villager/... до миграции продолжают работать:
public static void Talk(string who, List<string> lines, Action done = null)
```

Реализация: внутри строит одноразовый `DialogueScript`:
- id = `"$inline"` + `noHistory = true` (не трогает `seen.*`/`rep.*`);
- цепочка линейных узлов `n0 → n1 → … → nK-1 → null`, `speaker = who`, тексты = `lines`;
- если `done != null` — узлу `n0` добавляется `RunOnCloseAction(done)` (один раз, не дублируется);
- вызывает `TalkDialog(script, onClosed: null)`.

Поведенческие гарантии (фиксируем как контракт — UI-задача проверяет по этому списку):
1. `IsOpen`, `LastCloseFrame`, `SetPrompt` — имена и семантика не меняются.
2. `openFrame` ( подавление эха E в кадр открытия) и `LastCloseFrame` (запрет мгновенного пере-открытия в `PlayerInteract`, [PlayerInteract.cs:27-29](../Assets/Scripts/PlayerInteract.cs#L27-L29)) сохраняются дословно.
3. Открытие диалога при уже открытом: **донынешняя утечка исправляется** — перед заменой вызывается `activeRunner.Close()` (его `RunOnClose`-эффекты исполняются), затем стартует новый скрипт. Стек не поддерживается.
4. `DragonController` трогать нельзя: замок движения по `DialogueUI.IsOpen` ([DragonController.cs:109](../Assets/Scripts/DragonController.cs#L109)) и разрешение рыка во время диалога остаются; F-рык во время диалога по-прежнему вызывает `Altar.OnRoar` → цепочка `Talk*` не должна рекурсивно зависнуть (п.3 покрывает).
5. `PlayerInteract` не меняется вообще.

---

## 5. UI-контракт (что реализует ui-dev в `DialogueUI.cs`)

### 5.1 Новый публичный API DialogueUI

```csharp
public static bool TalkDialog(DialogueScript script, Action onClosed = null); // main вход; false, если ни один узел не прошёл
public static bool TalkScript(string scriptId, Action onClosed = null);       // обёртка над Database.Get + TalkDialog
public static DialogueRunner ActiveRunner { get; }                             // null, когда панель закрыта
// существующие, без изменений: Talk(...), IsOpen, LastCloseFrame, SetPrompt
```

### 5.2 Ввод (клавиатура/мышь в `DialogueUI.Update()`; всё `wasPressedThisFrame`, всё под `!sameFrame` guard с `openFrame`)

Линейный режим (у текущего узла нет видимых выборов):
- `E` / `Space` / `Enter` / ЛКМ: если typewriter не допечатан → допечатать мгновенно; иначе → `runner.Next()` (конец цепочки → `Close()`).
- `ESC`: `Close()` в любой момент (`RunOnClose`-эффекты исполняются — то же поведение, что сейчас с `onClose`).

Режим выборов (у текущего узла ≥1 видимый `DialogueChoice`):
- `↑`/`↓` — перемещение курсора (wrap-around); цифры `1..9` — прямой выбор; ЛКМ по строке выбора — выбор;
- `E`/`Space`/`Enter` — подтвердить текущий выбор → `runner.Choose(index)`;
- прокрутки списка нет (макс. observedNeed — 4 варианта; контейнер рассчитан на 5 строк), при >5 — кликабельная прокрутка стрелками;
- typewriter на тексте узла не закончен → выборы скрыты, подтверждающая клавиша сначала допечатывает текст;
- `ESC` — закрыть (без возврата к предыдущему узлу).

### 5.3 Рендер

- Панель: та же runtime-сборка (`Build()`), `panel` 1000×150 у нижнего края; **высоту панели и body сделать адаптивными**: при наличии выборов панель расширяется до `1000×(150 + 28*choices)`, body сжимается на ту же величину (чистая арифметика `sizeDelta`, LayoutGroup не нужен — стилистика проекта).
- Новый объект `choicesRoot` (VerticalLayout-подобная ручная раскладка, по строке `Text` height 28, fontSize 19): выбранный — префикс `▶ ` и цвет `#ffe9c9`, остальные `#c9cfdd`. Строки кликабельны через `RectTransformUtility.RectangleContainsScreenPoint(rt, mousePos, null)` — **GraphicRaycaster/EventSystem не добавляем** (мышь уже полится, как LMB-адванс).
- Цвет имени: `colorHex` узла → `HtmlUtility`-цвет `nameText`; дефолт — текущий `#FFBF59`; дракон-спикеры — `#B9D7FF` (константа `DialogueUI.DragonColorHex`). Поле `portrait` в v1 не рендерится.
- Типрайтер: константа `typeSpeed = 45f` символов/сек, `Time.unscaledDeltaTime`, полная дозапись по подтверждающей клавише (§5.2).
- `promptText` во время диалога: `«E — далее · ↑↓ выбор · Esc — закрыть»` (в режиме выборов — `«↑↓ — выбор · E — подтвердить»`); `trackerText` не меняется.
- Все новые `Text`: `raycastTarget = false`, как существующие (клики по выборам — ручной хит-тест, не UI raycast).

---

## 6. Специфика дракона: невербальные реакции

Дракон — это игрок. Поэтому выборы в репликах NPC — **реакции тела**, не реплики:

Канонический набор (использовать как словарь, не изобретать синонимов без нужды):

| text выбора | Смысл | Типовой эффект |
|---|---|---|
| `Промолчать` | выдержка, нейтралитет | обычно без эффекта или +1 «тебя слушают» |
| `Медленно кивнуть головой` | согласие/уважение | `+2..3` доверия |
| `Рыкнуть в ответ` | угроза/самоутверждение | `−3..−6` доверия, флаги `*_defied`, `kess_growled` |
| `Коснуться когтем земли` | «я помню / принято» | `+1..2`, ритуальные флаги |
| `Показать пустые пасть и когти` | жест безоружности | `+2..4`, флаги `*_peaceful` |
| `Отвернуться` | пренебрежение/спокойствие | `−1..0` |
| `Медленно лечь у огня` | принять правила | `+3`, `elder_sat` |

Правила:
- **Рык-выбор НЕ должен дёргать `DragonController.Roared`** — иначе `Altar.OnRoar` загорит алтарь из диалога. Текстовая реплика «(Ты рычишь...)» + опционально `Callback`-эффект с `audioSource.PlayOneShot` (через `DragonController.Instance` — приватный AudioSource недоступен → завести в DragonController `public static void PlayRoarSfx()` — ОДНА строка добавления, единственное изменение DragonController во всей задаче).
- Реплики-реакции дракона оформляются отдельными узлами: `speaker: "Ты"` (или имя NPC не меняется — узел остаётся от NPC, а реакция — следующий узел с `speaker: "Ты"`, `colorHex: "#B9D7FF"`, текст с скобками: `(Ты медленно опускаешь голову, признавая старика.)`).
- Тон — сдержанное фэнтези, как в существующих текстах: короткие фразы, без пафоса, многоточия, «долина/огонь/память» лексика. Никаких механик в тексте игрока, кроме скобочных ремарок.
- Имена флагов реакций: `<npc>_<реакция>` в прошедшем: `elder_sat`, `elder_defied`, `kess_growled`, `mila_bowed`.

---

## 7. План миграции NPC

Общее: тела `Interact(GameObject)` сокращаются до `DialogueUI.TalkScript("<id>", ...)`; `Prompt` не меняется; `Villager.Update` (flee-логика) не меняется, кроме перехода на скрипт; `QuestSystem.AddProgress` в `Altar.OnRoar` остаётся кодом (геймплей), доверие и тексты переезжают в скрипты (тайминг`AddTrust` почти совпадает — см. altar ниже).

### 7.1 Elder → скрипт `elder.main`

Узлы (в порядке объявления; доверие `t`):

1. `n_first` — t<20, `IfSeen(0,1)` — текущие строки 1–2 (t<20); onEnter: `Flag("spoke_elder_once")`, `Trust(3,"старейшина не прогнал тебя")` (сейчас это `after` — перенос на вход, см. §7.6).
2. `n_sit` — t<20, `IfSeenAtLeast(1)` — короткая повторная реплика + **выборы реакций** (§6): Лечь (+3, `elder_sat`) / Рыкнуть (−4, `elder_defied`) / Отвернуться (−1).
3. `n_spark_intro` — 20≤t<40, `IfQuest("fireflies", Done, negate:true)`, `IfSeen(0,1)` — искры/обряд (текущие 3 строки), разбить на 2 узла; второй узел с выборов нет.
4. `n_spark_repeat` — те же границы, `IfSeen(1)` — «Прыгнул сквозь искры? Долина помнит твой запах.»
5. `n_to_altar` — `fireflies` Done, `altar` не Done → «рыкни у алтаря (F)».
6. `n_to_ember` — `altar` Done, `ember` не Done → «Север, Последний Алтарь; дорога — через Милу».
7. `n_finale` — `ember` Done → «Север пылает янтарём…» + `Trust(2,"вечер у костра")`.
8. `n_catchall` — без условий — «Сядь у огня, дракон. Мне нечего добавить.» (гарантия запуска).

Квест-эффекты (`QuestSetAvailable("fireflies")` + `QuestStart("fireflies")`) вешаются на `n_spark_intro` как onEnter (было в `after`).

### 7.2 Villager (Мила) → скрипты `mila.main`, `mila.flee`

`mila.flee` (замена inline в `Villager.Update`):
- `n_warn` — `IfFlag("mila_warned", false)` — текущие 2 строки; onEnter `Flag("mila_warned")`. **Изменение поведения**: предупреждение теперь одноразово на аккаунт (раньше `warned` — runtime-bool, сбрасывался при перезаходе в сцену). Локальное `warned` оставить как кэш и ставить вместе с флагом (дешевле, чем читать PlayerPrefs каждый кадр).
- `n_catchall` — без условий → скрипт фактически «проглатывает» повторные flee-попытки без вывода (Start()→false, панель не мигает).

`mila.main` (в порядке объявления; границы точно из кода):
1. `n_fear` — t<20, `IfSeen(0,1)` — «П-пожалуйста, не ешь меня!…» (2 строки) + `Flag("mila_met")`.
2. `n_fear_repeat` — t<20, `IfSeen(1)` — «Мила отступает к воде, прижимая корзинку к груди.» + выбор `Показать пустые пасть и когти` → `mila.calm` узел: `Trust(2,"Мила заметила жест")`, `Flag("mila_saw_gesture")`.
3. `n_wary` — 20≤t<50, `IfSeen(0,1)` — алтарь у пруда (2 строки) → onEnter `Trust(5,"Мила заговорила с тобой")` + `QuestAvailable("altar")` + `QuestStart("altar")` — **ровно текущая логика** (учесть: QuestStart у уже Active — no-op, безопасно).
4. `n_wary_await` — 20≤t<50, `IfSeen(1)`, `IfQuest("altar", Done, negate:true)` — «Ну что, разбудил камень?»
5. `n_send_ember` — t≥50, `IfQuest("ember", Done, negate:true)`, `IfQuest("altar", Done)` — север; onEnter `QuestAvailable("ember")+QuestStart("ember")` (сейчас обёрнуто в `after`-проверку — onEnter-эффекты QuestSystem сами идемпотентны).
6. `n_after_ember` — t≥50, `IfQuest("ember", Done)` — «Огонь на севере горит…» (2 строки).
7. `n_catchall` — «Мила молча перебирает траву и косится на тебя.»

### 7.3 Ashwarden (Кесс) → скрипт `kess.main`

1. `n_hostile` — t<45 — текущие 2 строки; **выбор**: `Рыкнуть в ответ` (→`n_growl`: реплика «Он не моргнул. Запишет.» + `Flag("kess_growled")`, `Trust(-2,"дознаватель не струсил")`) / `Промолчать` (→`n_silent`: «Кесс усмехается…» без эффекта) / `Кивнуть` (→`n_nod`: `Flag("kess_parley")`, `Trust(1,"он ответил тебе жестом")`).
2. `n_known` — t≥45 — 3 строки финала; onEnter: `Flag("kess_known")` (замена ручного `q.know.ashwarden`, мост §3.4).
3. `n_catchall` — «Незнакомец уже ушёл в туман. Пахнет гарью и чужим интересом.»

### 7.4 Altar → скрипты `altar.*` (Altar.cs сам выбирает id)

| id | когда | содержимое |
|---|---|---|
| `altar.silent` | isFinal && ember не Active/Done | текущие 2 строки |
| `altar.awaken.pond` | не isFinal, первое зажжение | 2 строки + `Trust(15,"алтарь у пруда пробуждён")` |
| `altar.awaken.north` | isFinal, первое зажжение | 2 строки + `Trust(20,"Пламя долины восстановлено")` |
| `altar.rekindle.pond` | не isFinal, уже Done (replay) | «Огонь у пруда снова с тобой.» |
| `altar.rekindle.north` | isFinal, replay | «Северный огонь горит. Долина помнит обряд.» |
| `altar.touch.cold` | Interact, не lit | «Холодный камень в трещинах…» + «Попробуй рыкнуть (F).» |
| `altar.touch.lit.pond` / `altar.touch.lit.north` | Interact, lit | однострочники |

`AddTrust` переезжает в onEnter соответствующего узла (применяется при показе — раньше при закрытии; различие несущественно, т.к. `AddProgress`/зажжение остаются в коде ДО показа).

### 7.5 IntroTrigger → скрипт `intro.main`

4 узла = 4 текущие строки (спикер «Последний дракон», `colorHex #B9D7FF`), между парами — `n2a` с выбором: `Идти к костру` (End) / `Рыкнуть на прощание` (→ «Эхо ушло в туман. Люди услышат.» `Trust(-1),"первый рык услышала долина"`, End). Gate «не показывать после главы» остаётся в `IntroTrigger.Fire()` (`QuestSystem.IsDone("ember")`); seen-счётчик скрипта сам даёт вариант «повторного входа в главу» при отладке — узлы `n1_rerun`... опционально, catch-all не обязателен (панель при false не откроется).

### 7.6 Правила переноса `after`-колбэков (соглашение)

- Колбэки с **геймплеем** (`QuestSystem.SetAvailable/Start`, `TrustSystem.Add`) → onEnter-эффекты того же узла, на котором NPC это говорит (порядок «сначала текст, на закрытии эффект» для игрока не читаем; onEnter устойчивее: эффект не теряется, если диалог заменён другим — §4 п.3).
- Колбэки с **цепочкой диалогов** (IntroTrigger) → либо один скрипт с узлами (предпочтительно), либо `OnCloseScript`.

### 7.7 Новая карта флагов

| флаг | кто ставит | кто читает |
|---|---|---|
| `spoke_elder_once` | elder.n_first | elder-ветки, будущая гл.2 |
| `elder_sat` / `elder_defied` | выборы elder.n_sit | гл.2 |
| `mila_met`, `mila_warned` | mila.main n_fear / mila.flee | гл.2 |
| `mila_saw_gesture`, `mila_bowed` | выборы mila | гл.2 |
| `kess_known` (мост от `q.know.ashwarden`) | kess.n_known | условия Kess |
| `kess_growled`, `kess_parley` | выборы kess.n_hostile | гл.2 |

---

## 8. DialogueDatabase / DialogueRunner — сигнатуры (фиксируются)

```csharp
public static class DialogueDatabase
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void Boot();                 // BridgeLegacyFlags(); RegisterBuiltins(); LoadJsonOverrides();
    public static void Register(DialogueScript s);          // перезапись по id; Debug.LogError на null/dup
    public static DialogueScript Get(string id);            // null, если нет
    public static bool Has(string id);
    public static IReadOnlyCollection<string> AllIds { get; }
    public static string ToJson(string id);                 // экспорт для Resources/Dialogues (меню опц.)
    static void RegisterBuiltins();             // ElderDialogues/VillagerDialogues/AshwardenDialogues/AltarDialogues/IntroDialogues .Build()
    static void LoadJsonOverrides();            // Resources.LoadAll<TextAsset>("Dialogues") → FromJson → Register
    static void BridgeLegacyFlags();            // §3.4
}

public sealed class DialogueRunner
{
    public DialogueRunner(DialogueScript script);
    public DialogueScript Script { get; }
    public DialogueNode Current { get; }                      // null до Start и после Finish
    public IReadOnlyList<DialogueChoice> VisibleChoices { get; } // отфильтровано условиями
    public bool HasChoices { get; }                           // Current!=null && VisibleChoices.Count>0
    public bool Finished { get; }
    public bool Start();   // entry resolution; true если первый узел показан; делает BumpSeen (если !noHistory) и сохраняет snapshot seen
    public bool Next();    // true = показали следующий узел; false = скрипт завершился (сам вызывает Finish-очередь? НЕТ — финализация только в Close())
    public void Choose(int visibleIndex);  // эффекты выбора; переход по choice.next (с conditions-пропуском) или завершение
    public void Close();   // идемпотентно: исполняет очередь RunOnClose* в порядке постановки
}
```

Диалог завершается, когда `Next()/Choose()` привели к `next == null`: runner ставит `Finished=true`; `DialogueUI` на следующем шаге скрывает панель и вызывает `runner.Close()`.

---

## 9. Границы и проверки готовности

- Единственное изменение `DragonController.cs`: `public static void PlayRoarSfx()` (§6). Остальное — новые файлы + правки `DialogueUI.cs` + `Elder/Villager/Ashwarden/Altar/IntroTrigger` (тела `Interact/Fire` → `TalkScript`).
- Приёмка core-dev: сборка компилируется (`recompile_scripts` без ошибок); `Build()`-ы всех скриптов валидны; диалог без условий (catch-all) запускается; старый `Talk` shim листается как раньше.
- Приёмка ui-dev: §5.2 чек-лист ввода + §4 список гарантий; smoke: открыть elder.main, дойти до выборов, подтвердить Enter'ом и мышью, ESC, эхо-защиты openFrame/LastCloseFrame (быстрое E-E не «склеивает» две реплики за один кадр открытия; закрытие диалога не открывает его заново в тот же кадр).
- Порядок реализации: (1) DialogueData/Flags/Conditions/Effects/Builder → (2) Database/Runner → (3) DialogueUI (шим Talk через runner) → (4) Dialogues/*.cs + миграция NPC → (5) JSON-оверрайд как опциональный последний шаг.
