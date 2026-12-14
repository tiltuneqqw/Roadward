# Roadward (`LetTheDeadManTalk`) — Архітектура проєкту

## Концепція та стек
3D low-poly **chill auto-farm ARPG** з ізометричною камерою (`36°`, offset `(17.9, 18.4, 17.9)`, `FOV 30°`) у стилі Albion Online / PoE maps. Git-репозиторій називається `Roadward`; `project.godot`, `LetTheDeadManTalk.csproj` і C#-неймспейси — `LetTheDeadManTalk`.

- **Стек:** Godot 4.8 (.NET / C#, `net10.0`, `Nullable=enable`), рендерер `mobile` (D3D12), Jolt Physics (`physics_interpolation=true`)
- **Сцени / Autoload:** старт `scenes/Hideout.tscn`, ран `scenes/MainArena.tscn`; autoload `SceneTransitionFader` (`scripts/ui/SceneTransitionFader.cs`)

## Структура проєкту
- `scenes/` — `Hideout.tscn` (старт/хаб), `MainArena.tscn` (бойовий ран)
- `scripts/core/` — карти, біоми, річки, трава, NavMesh, камера, світло, ріг-анімації, моделі JSON-даних, формули захисту/луту, `DebugTestState`
- `scripts/entities/` — `Player`, `PlayerInventory`, `SkillController`, вороги (`Enemy*`, `MobPack`) і `skills/` (`ISkillExecution`)
- `scripts/inventory/` — сейви, `PlayerProfile`, `StatAggregator`, екіп, рюкзак `6×5`, матеріали, афікси, `ForgeService`
- `scripts/passives/` — радіальне дерево навичок (`PassiveTreeModels`, `PassiveTreeTemplateModels`, `PassiveTreeTemplateBuilder`, `PassiveTreeDatabase`, `PassiveTreeState`, `PassiveTreeService`, `PassiveCombatRuntime`)
- `scripts/hideout/` — хаб, багаття, станції та 3D-дошка експедицій
- `scripts/ui/` — HUD, `Inventory`/`Forge`/`PassiveTree` UI, `DebugTestPanel`, debug-хітбокси, VFX, HP-бари, `SceneTransitionFader`
- `assets/` — 3D-моделі (`player/`, `enemies/`, `weapons/`, `nature/`, `buildings/`, `decoration/`, `inner/`, `animations/`) і 9 шейдерів (`assets/shaders/`)
- `data/` (джерело істини для балансу):
  - бій/екіп: `combat_balance.json`, `weapons.json`, `armor.json`, `skills.json`, `enemy_weapons.json`, `passive_tree.json`
  - світ/карти: `map_definitions.json`, `biomes.json`, `lighting_presets.json`, `expedition_board_biomes.json`
  - крафт/лут: `materials.json`, `affixes.json`, `affix_slots.json`, `upgrade_currencies.json`, `craft_stones.json`, `loot_table.json`

## Правила розробки та Gotchas
1. **Модульність C#:** ~150–200 рядків максимум на файл, **1 скрипт = 1 відповідальність**.
2. **Сувора типізація та data-driven баланс:** явні типи; усі числа балансу лише в `data/*.json` (не дублювати в коді чи доках).
3. **Low-poly візуал (Mobile):** 3D-асети з `assets/` і легкі шейдери; замість SSAO — `ContactShadow.cs` + Height-AO у шейдерах оточення.
4. **Верифікація:** після будь-яких змін у C# обов'язково запускати `dotnet build` (0 помилок).
5. **Підтримка `PROJECT.md`:** оновлювати існуючі рядки **in-place** при зміні архітектури/контрактів; не вести changelog; не чіпати `PROJECT.md`, якщо правилися лише числа в `data/*.json`.

### Критичні правила та підводні камені (Gotchas)
- **Шейдер оклюдерів (`forest_occluder_cutout.gdshader`):** усі перекриваючі асети в `data/biomes.json` мають мати `applyCutout: true` і підключатися через `MapGeometryBuilder.ApplyCutoutOverride` + `IsoCameraRig.SetOccluderMaterials` без перетирання текстурного атласу.
- **Ротації моделей (`rotationDeg`):** зброя ворогів у `data/enemy_weapons.json` має ненульові кути (арбалети `[0, 180, 0]`, сокири `[0, -90, 0]`); перевіряти `rotationDeg` і сокет (`handslot.r`/`l`).
- **Блок і екіп:** щит блокує **лише `Physical`** (мілі/снаряди), ніколи `Magical`. Гравець: `IsOffHandOnly` не ставиться в `MainHand`, `IsTwoHanded` — в `OffHand`, `Quiver` вимагає `Bow` у `MainHand`. Вороги (`EnemyWeaponDefinition.CanPairWithOffHand`): `2H + off-hand` лише для босів.
- **Стати, сейви, сцени:** фінальні стати рахуються лише через `PlayerStatsAggregator.Compute` (подія `PlayerProfileService.ProfileChanged`). `JsonFileSaveStorage` (`user://player_profile_v1.json`) перестворює сейви нижче `CurrentFormatVersion`. Переходи сцен — через `SceneTransitionFader.TransitionToScene`.

## Архітектура систем

### Генерація карт і біоми
- **Карта і навігація:** `MapGenerator.cs`, `MapGeometryBuilder.cs`, `MapDataModels.cs`, `ArenaNavigationBaker.cs` (синхронний `BakeNow()` зі статичних колайдерів). Детермінована генерація за `MapSeed` (`0` = рандом) уздовж однієї з 4 діагоналей 45° із перевіркою стежки (`IsInsideWalkableClearance`) і авторестартом після боса.
- **Біоми та річки:** `BiomeModels.cs`, `RiverBuilder.cs`, `data/biomes.json` (`forest`, `meadow`, `mountain`; `desert` вимкнений `enabled: false`). Варіація `hasRiver` додає перпендикулярні річки з містком (`pallet.gltf`), nav-бар'єрами й `river_water.gdshader`; без неї частина біомів спавнить бокові декоративні річки.
- **Трава, світло, камера:** `FoliageScatter.cs` (`MultiMeshInstance3D` + `foliage_wind.gdshader`, чисто на стежці), `LightingController.cs` (`data/lighting_presets.json`, AgX, Glow, `HeroLanternLight`), `AtmosphereParticles.cs` (`soft_particle.gdshader`), `IsoCameraRig.cs` (`FollowIsometric`/`Cinematic`, до 8 фокус-точок для dither-cutout).

### Бойова система та скіли
- **Герой і урон:** `Player.cs` (`Knight.glb`, `RigAnimationLoader.cs`, `BalanceConfig.cs`, `data/combat_balance.json`) — авто-навігація та бій. Базові атаки й фіз-скіли йдуть через `PlayerInventory.RollPhysicalDamage` (ролл `Min..Max` × множник скілу × `BackAttack` × крит).
- **Поліморфні скіли:** `SkillModels.cs`, `SkillController.cs`, `scripts/entities/skills/` (`ISkillExecution`, `SkillAreaHelper.cs`), `data/skills.json`. Поліморфізм за `"kind"` (`cleave`, `leap`, `spin`, `shield_charge`, `shield_bash`, `stab`), флагові `SkillType` (`Physical`/`Magical`/`Movement`), автокаст за `priority` і глобальний делей, масштабований від AS.
- **Активація та умови:** `activationConditions` перевіряє `minRange..maxRange` і вагову суму за рідкістю `minTargetsByRarity` (`Σ(1 / threshold_rarity) >= 1.0`). Фільтрація зброєю — OR-список `weaponRequirements`; удар у спину (`Enemy.IsBackAttackFrom`) застосовує `backAttackDamageMultiplier`.

### Вороги та агро
- **Агро та АІ:** `MobPack.cs`, `Enemy.cs`, `EnemyCombatBrain.cs`, `EnemyProjectile.cs`, `data/map_definitions.json`. Детекція гравця в `aggroRadius` або отриманий урон будить увесь пак (`TriggerPackAggro`); мілішники зближуються з розштовхуванням, дальники й бос-маг стріляють із місця.
- **Зброя та скейлінг:** `EnemyWeaponModels.cs`, `data/enemy_weapons.json` (`hands`, `isOffHandOnly`, `damageType`, `rotationDeg`, `blockChancePercent`, `modelPaths`). HP і урон масштабуються експоненційно за рівнем карти (`levelHpGrowthFactor`, `levelDamageGrowthFactor`) та складністю експедиції.

### Інвентар, стати та захист
- **Профіль і сейв:** `ISaveStorage.cs`, `PlayerProfile.cs`, `PlayerProfileService.cs`, `BackpackModels.cs`. Зберігає `MaxUnlockedLevel`, `Gold`, `PassiveTree`, 7 слотів екіпу (`MainHand`, `OffHand`, `Helmet`, `Chest`, `Pants`, `Gloves`, `Boots`) і `6×5` 1×1 рюкзак (екіп, стакабельні `UpgradeCurrency`/`CraftStone`/`PassiveOrb`). Старт: `Wooden` меч+щит і `Copper Plate` сет, `0 Gold`.
- **Матеріали, теги, афікси:** `EquipmentInstance.cs`, `MaterialModels.cs`, `AffixModels.cs`, `AffixSlotModels.cs`, `AffixRollService.cs`. Кожен предмет у `weapons.json`/`armor.json` — єдиний базовий екземпляр із тегами, масштабований `statMultipliers` із `materials.json`. Кількість слотів — у `affix_slots.json`, пул тегових афіксів (без дублікатів) — у `affixes.json`.
- **Агрегація та захист:** `StatAggregator.cs` (`PlayerStatsAggregator`) зводить базу, екіп, афікси, статичні пасивки й зовнішні `StatModifier` (`PassiveCombatRuntime`); HP = `(baseHp + flatHp) * (1 + sumHpPct%)`. `DefenseCalculator.ResolveIncomingHit`: **`Evasion → Shield Block (Physical only) → Armor DR → Phantom Veil → HP`**; реген `Phantom Veil` — у `armor.json`.
- **Дерево пасивних навичок:** `data/passive_tree.json`, `scripts/passives/`, `PassiveTreeWindowUi.cs` / `PassiveTreeCanvas.cs` / `PassiveTreeRenderer.cs`. Радіальний граф із 12 гілок (`Origin`, `Minor`, `Major`, `Crucial`, `Core` + перехресні Bridge Core між сусідніми гілками), розширюваний через JSON. Прокачка споживає `PassiveOrb` із рюкзака (одноразовий дроп за перше вбивство боса кожного рівня у `LootResolver`), респек за `Gold` з BFS-перевіркою зв'язності та поверненням орба. `PassiveCombatRuntime` веде тригери `OnKill`/`OnAttack`/`OnCrit`/`OnEvade`/`OnBlock`/`OnHitTaken`, тимчасові й зонально-стакабельні бафи (скидаються при зміні карти), скейлінг CDR і AoE.

### Лут, прогресія, Кузня та Hideout
- **Лут і прогресія:** `LootSystem.cs` (`LootResolver`), `LootDropVisual.cs`, `loot_table.json`, `upgrade_currencies.json`, `craft_stones.json`. Формула дропу (`Gold`, злитки `Upgrade Currency`, кристали `Reroll Stone`): `base * (1 + area_lvl * weight) * (1 + monster_rarity) * (1 + area_diff)` із фільтром по рівню й рідкості; автопідбір у профіль. Проходження `Lv.N` відкриває `Lv.N+1`.
- **Кузня:** `ForgeService.cs`, `ForgeWindowUi.cs`, `ForgeUpgradeView.cs`, `ForgeRerollView.cs`. Дві вкладки: `UPGRADE` (удари молотом за `Gold + Upgrade Currency`, гарантований кап + `instantUpgradeChance`) і `REROLL AFFIXES` (`Roll Empty` / `Reroll All` за `Reroll Stone` з авторекомендацією `StoneTier <= item.MaxAffixTier` і переглядом `Min–Max`).
- **Hideout і дошка експедицій:** `scripts/hideout/`, `ExpeditionLaunchConfig.cs`, `expedition_board_biomes.json`. Старт із Welcome Menu біля нічного багаття (`HideoutCampfire`, `HideoutHero`, пресет `night`), далі хаб зі станціями (`Trade Board`, `Forge`, `Stash`, `Expedition`). Стіл `Expedition` (`ExpeditionHexBoard`, `ExpeditionBoardContentGenerator`, `HexTileFlipAnimator`) має 19-гексову 3D-мапу біома й дієгетичні контролі (`ExpeditionArrowHex`, `ExpeditionRegionHex`, `ExpeditionDifficultyHex`, `ExpeditionLevelHex`, `ExpeditionStartHexGroup`).

### UI, VFX та Debug
- **UI:** `HideoutWelcomeUi.cs`, `HideoutHud.cs`, `ExpeditionBoardUi.cs`, `MapRunHud.cs`, `InventoryWindowUi.cs`, `PassiveTreeWindowUi.cs`, `InventoryUiTheme.cs`. Інвентар (`I`) та дерево пасивок (`P`) відкриваються у `Hideout`/`MainArena` (інвентар: ЛКМ переміщення/свап/стак, ПКМ екіп/зняття; дерево: pan/zoom, ЛКМ прокачка, ПКМ респек); `MapRunHud` показує seed, біом, КД/статус зброї, активні бафи пасивок, `Back x`, лут і вихід у `Hideout`.
- **VFX / World-space:** `AttackSlashVfx.cs`, `PhysicalSkillVfx.cs`, `ContactShadow.cs` (`contact_shadow.gdshader`), `FloatingDamageNumber.cs`, `WorldHealthBar.cs` (`health_bar_3d.gdshader`).
- **Debug Mode:** `DebugTestState.cs`, `DebugTestPanel.cs`, `SkillHitboxDebugVisual.cs`, `ActiveSkillScanDebug.cs` — персистентна між ранами панель: `Ignore Weapon Requirements`, `NoCooldown`, `Show Skill Hitboxes` (3D-зони пораження й живий скан активних скілів).
