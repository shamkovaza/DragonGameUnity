# DragonGameUnity

Unity-проект игры про дракона: третья перспектива, исследование долины, узловая диалоговая система с NPC, доверием и квестами.

## Стек

- **Unity**: `6000.6.11f1` (Unity 6)
- **Рендер**: URP (`com.unity.render-pipelines.universal` 17.6.0)
- **Ввод**: Input System 1.20.1
- **UI**: uGUI 2.6.0
- **Модели**: GLB через `com.unity.cloud.gltfast`

Открывайте проект этим редактором: Unity Hub → *Add project from disk* → выберите корень репозитория. После первого открытия Editor сам скачает пакеты из `Packages/manifest.json` и пересоберёт `Library/`.

## Структура

```
Assets/
  Scenes/                 SampleScene.unity, Valley.unity (основная локация)
  Scripts/                DragonController, ThirdPersonCamera, PlayerInteract,
                          Interactable, TrustSystem, QuestSystem, DialogueUI, ...
    Dialogue/             ядро диалоговой системы: DialogueScript, DialogueRunner,
                          DialogueBuilder, DialogueConditions/Effects, DialogueFlags,
                          DialogueDatabase (код + JSON-оверрайды из Resources)
      Dialogues/          ElderDialogue, VillagerDialogue, AshwardenDialogue,
                          AltarDialogue, IntroDialogue
    Visual/               EmberParticles, WaterShimmer
  Prefabs/                DragonPerson.prefab
  Models/                 DragonPersonWithAnimation_merged.glb
  AnimatorControllers/    DragonPerson.controller
  Materials/  Settings/   URP-ассеты (PC/Mobile RP assets, volume profiles)
  Resources/Audio/        footsteps, jump, land, roar
docs/
  DialogueSystemDesign.md спецификация диалоговой системы
```

## Диалоговая система

Реплики описаны кодом через fluent-билдер (`DScript` / `DNode` / `DChoice`) — без creation-ассетов в редакторе. Узлы поддерживают условия (флаги, уровень доверия, состояние квестов), эффекты и выборы с реакциями дракона. Полная спецификация: [docs/DialogueSystemDesign.md](docs/DialogueSystemDesign.md).

## Что не в репозитории

Стандартный Unity `.gitignore` исключает генерируемое и локальное: `Library/`, `Temp/`, `Obj/`, `Build/`, `Logs/`, `UserSettings/`, `.agent-teams/` и ad-hoc бэкапы `_dialogue_backup_*/`, `_dialogue_round1_baseline/`.

## Сборка

В Editor: `File → Build Settings` → добавьте `Assets/Scenes/Valley.unity` в сцены → *Build*.
