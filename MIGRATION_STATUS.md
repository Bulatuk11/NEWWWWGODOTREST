# IRONFALL Survival — Статус полной миграции на Godot 4.3 .NET (C#)

Этот каталог (`/godot/`) содержит автономный проект **Godot 4.3+ (.NET / C#)**, полностью перенесённый из оригинального браузерного проекта (Three.js / React / TypeScript / SQLite) с сохранением исходного проекта без изменений.

## Перенесённые системы и архитектура

1. **Ядро (`scripts/core/`)**:
   - `GameTypes.cs` — все константы (`MaxHunger = 500`, `MaxThirst = 250`, `WorldHalfSize = 1300`, `GridSize = 4`), структуры предметов, рецептов, монументов, построек, скинов, кланов.
   - `EventBus.cs` — центральная шина событий игры.
   - `GameData.cs` — загрузка JSON-таблиц (`items.json`, `research_tree.json`, `loot_config.json`, `world_config.json`, `monument_instances.json`, `materials.json`, `weapon_meta.json`, `skins.json`), расчёт характеристик оружия с обвесами, генератор лута и переработчик.
   - `MaterialBank.cs` — PBR-библиотека (73 материала, 252 текстуры `albedo/normal/roughness/ao/metalness`), загрузка 108 SVG-иконок и система скинов Мастерской.
   - `GameConfig.cs` — сохранение и применение настроек графики, звука, прицела и раскладки клавиш (`user://settings.json`).
   - `NetworkManager.cs` — мультиплеер на базе `ENetMultiplayerPeer` (одиночная игра, Host, Client, синхронизация позиций/построек/чата через `[Rpc]`).

2. **Мир и окружение (`scripts/world/`, `assets/shaders/`)**:
   - `WorldNoise.cs` — точный порт генератора карты `2600×2600 м` (сид `133742`), биомы (`ocean`, `beach`, `plains`, `forest`, `swamp`, `desert`, `mountain`, `snow`), дороги, реки, ручьи, радиационные и безопасные зоны, точки спавна.
   - `TerrainChunkStreamer.cs` — чанки ландшафта 12×12 (LOD0/LOD1) с вершинными цветами и физическими тримеш-коллайдерами вокруг игрока + `terrain.gdshader`.
   - `WaterSystem.cs`, `GrassSystem.cs`, `WeatherDayNight.cs` — океан/реки/озёра/водопады/лёд (`water.gdshader`), инстансированная трава с ветром (`grass_wind.gdshader`), 24-часовой цикл дня/ночи (`sky.gdshader`), 8 типов погоды с частицами дождя и снега.
   - `ResourceNodeManager.cs` — `MultiMeshInstance3D` деревья (с механикой красной зоны `X` на стволе), каменные/рудные/серные/HQM жилы и кусты конопли.
   - `MonumentManager.cs` — стриминг 23 монументов и 2 мостов из `.glb`, их коллайдеры, освещение, придорожные бочки, ящики лута, считыватели зелёных/синих/красных ключ-карт и переработчики.
   - `WorldEventManager.cs` — грузовой самолёт + AirDrop, патрульный вертолёт с лутом после сбития, заблокированные элитные ящики и тревога Нефтевышки.
   - `WorldSession.cs` — координатор мира, лучевое взаимодействие `[E]`, обработка попаданий, смерть/трупы/возрождение, автосохранение каждые 30 сек. и админ-консоль `F1`.

3. **Игрок, оружие, крафт, строительство, ИИ, транспорт и сохранения**:
   - `PlayerController.cs`, `PlayerVitals.cs`, `FirstPersonViewmodel.cs` — движение (ходьба, спринт, присед, плавание, ныряние, свободный обзор `Alt`, 3-е лицо `V`), показатели выживания, вьюмодель с костями, фонариком, лазером и сокетами обвесов.
   - `InventorySystem.cs`, `WeaponController.cs` — 24 слота + 6 хотбар + 8 экипировки, баллистика/дробь/стрелы/ракеты/взрывчатка (C4, Satchel), перезарядка, отдача.
   - `CraftingManager.cs`, `ProcessingStation.cs` — крафт с очередью и отменой, верстаки 1–3, дерево исследований (`TechTree`), костёр, печь, нефтепереработка, исследовательский стол и переработчик.
   - `BuildingRules.cs`, `BuildingManager.cs` — 30 строительных элементов, привязка к сокетам (фундаменты, треугольники, стены, двери, люки, ставни), 5 уровней улучшения (`twig` → `armored`), кодовые замки и шкаф (TC).
   - `NpcManager.cs`, `WildlifeManager.cs`, `VehicleManager.cs` — 6 ролей NPC (включая торговца и тяжёлых учёных), 4 вида животных, автомобили и лодки RHIB.
   - `AudioManager.cs`, `SaveSystem.cs` — 91 MP3-звук, подводный фильтр, SQLite (`Microsoft.Data.Sqlite`) для каталога серверов/скинов (`ironfall.db`) и сохранения мира.

4. **Интерфейс и сцены (`scripts/ui/`, `scenes/`)**:
   - `MainMenuUI.cs` — главное меню, браузер серверов, подключение ENet, 3D-предпросмотр персонажа, мастерская скинов, настройки, экраны загрузки.
   - `WorldMapUI.cs` — интерактивная карта `26×26` (`A1–Z26`) с дорогами, POI, спальниками, событиями, зумом и панорамированием.
   - `GameHudAndMenus.cs` — HUD (компас, виталы, прицел, хитмаркер, хотбар, чат, уведомления, киллфид) и все игровые окна (`Tab`, `Q`, `T`, `G`, `U`, `F1`, `Esc`, станции, торговец, строительное меню, киянка, код-замок, экран смерти).

## Что проверено и что требует запуска на Windows

- **Проверено статически в Linux-контейнере**:
  - Все 147 `.glb`-моделей, 252 `.png`-PBR-текстуры, 108 `.svg`-иконок, 91 `.mp3`-аудиофайл, 3 `.jpg` экрана загрузки, 5 `.gdshader`-шейдеров.
  - Все 10 JSON-конфигов и 5 SQLite-баз данных (`PRAGMA quick_check = ok`).
  - Проведён полный аудит всех 34 C#-скриптов на совместимость с **Godot 4.3 .NET (`Godot.NET.Sdk/4.3.0`)** и **.NET 8**:
    - `NetworkManager.cs`: исправлена сигнатура события `RemoteChatReceived` (`Action<string, string, string>?`) под 3 аргумента в `Invoke(sender, channel, text)`.
    - `GameTypes.cs` + `BuildingRules.cs`, `WorldNoise.cs`, `TerrainChunkStreamer.cs`, `ResourceNodeManager.cs`, `MonumentManager.cs`: добавлен `GameMath.Hypot(float, float)` вместо несуществующего в .NET 8 `System.MathF.Hypot` (47 вызовов).
    - `WeatherDayNight.cs`, `FirstPersonViewmodel.cs`, `WeaponController.cs`: `BaseMaterial3D.ShadingMode.Unshaded` → `BaseMaterial3D.ShadingModeEnum.Unshaded`.
    - `MaterialBank.cs`: `AOEnabled`/`AOTexture` → `AoEnabled`/`AoTexture`.
    - `GameConfig.cs`: безопасное задание `Viewport.Msaa` и null-проверка `FileAccess.Open`.
    - `WeatherDayNight.cs`, `ResourceNodeManager.cs`: исправлено назначение материала на `BoxMesh.Material` и `ArrayMesh.SurfaceSetMaterial` / `PrimitiveMesh.Material`.
    - `MainMenuUI.cs`, `SaveSystem.cs`: убрано избыточное присваивание `AnchorsPreset` и добавлена null-проверка `FileAccess.Open`.
  - Скрипт `tools/verify_migration.py` (проверка путей `res://`, `.tscn`, баланса скобок C#, отсутствия заглушек, совместимости API Godot 4.3 / .NET 8 и арности событий `?.Invoke`).
- **НЕ выполнено в текущем окружении (нет `godot` и `dotnet` SDK в контейнере)**:
  - Реальная компиляция C#-проекта (`dotnet build` / сборка в Godot 4.3 .NET на Windows).
  - Импорт ассетов редактором Godot и запуск в рантайме.
  - Экспорт финального `.exe` под Windows (`build/IronfallSurvival.exe` через `export_presets.cfg`).

Для сборки `.exe` откройте `godot/project.godot` в **Godot 4.3+ (.NET)** с установленным **.NET 8.0 SDK**, нажмите **Build (Alt+B)** и выберите **Project → Export → Windows Desktop**.
