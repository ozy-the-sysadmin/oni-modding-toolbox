# Attributes, amounts, traits, effects, skills, schedules, stress and morale

Build: U60-763325 (public_testing, buildid 26714353). Verified: 2026-11-17; skill points, learning checks and bionic skills added the same day from the test mod work, which also corrected the morale-gate claim (code read; mod side not run); skill reset path added after the test mod review fixes (code read). 2026-11-18: Duplicant generation (`MinionStartingStats`) added from the test mod's DupeGeneration (code read; feature ran in game, U60-763612); SkillQueue ran in game. 2026-11-18 evening: effect stomp groups measured, the modifiers CSV, work efficiency boosts and a pointer to Bionic boosters (the test mod's MoreRooms and RobotBoosters). 2026-11-19: modifier
arithmetic, rot modifiers, suit durability and the Exosuit Durability perk (measured, batch 9), Athletics experience,
personalities (code read); later that day schedules ("Adding a shift", the save swap) and the Neural Vacillator
(the test mod's GymSchedule and BuildableVacillator, code read and run in game, batch 11a). Confidence: high (APIs and data
flow), medium (registration timing recipes, not run in game).
Read this when: you add or read a stat, buff/debuff, trait, skill or perk, change schedules or add a shift, touch
stress/morale, or the Neural Vacillator.
Related: duplicants-brains-chores.md, db-configs-and-buildings.md, entity-model.md, project-setup-and-harmony.md, strings-and-localisation.md, save-load-and-serialization.md, performance-and-threading.md.

## Summary

- Everything numeric on a dupe or critter hangs off the `Klei.AI.Modifiers` component: `go.GetAttributes()` (`Klei.AI.Attributes`), `go.GetAmounts()` (`Klei.AI.Amounts`), `go.GetSicknesses()`. Resources live in `Db.Get().Attributes`, `Db.Get().Amounts`, `Db.Get().effects`, `Db.Get().traits`, `Db.Get().AttributeConverters`, `Db.Get().Skills`, `Db.Get().SkillPerks`, `Db.Get().SkillGroups`. [code: AC/Klei.AI/ModifiersExtensions.cs; AC/ModifierSet.cs]
- An **attribute** value = `BaseValue` + sum of additive modifiers, then `+ |value| * sum(multipliers)`, then clamped (`Attribute.ClampTotalValue`). An **amount** (Stress, Calories, Breath, ...) is a stored `value` with three attributes `<Id>Min`, `<Id>Max`, `<Id>Delta`; the delta is per second and applied every 200 ms. [code: AC/Klei.AI/AttributeInstance.cs GetTotalValue; AC/Database/Amounts.cs CreateAmount]
- Buff/debuff: create an `Effect` (seconds; 600 s = 1 cycle), add `AttributeModifier`s, `Db.Get().effects.Add(effect)` once, then `go.GetComponent<Effects>().Add("MyEffectId", should_save: true)`. Re-adding refreshes the timer. [code: AC/Klei.AI/Effects.cs Add]
- Trait: `Db.Get().CreateTrait(id, name, desc, group, should_save, disabled_chore_groups, positive, is_valid_starter_trait)` plus `trait.Add(new AttributeModifier(...))`; give it to a dupe with `go.GetComponent<Traits>().Add(trait)` or a prefab's `Modifiers.initialTraits`. Random-roll eligibility needs an entry in `TUNING.DUPLICANTSTATS.GOODTRAITS/BADTRAITS/...`. [code: AC/ModifierSet.cs CreateTrait; AC/Klei.AI/Traits.cs Add]
- Skill: `new Database.Skill(id, name, desc, tier, hat, badge, skillGroupId, perks, priorSkills)` added to `Db.Get().Skills`; perks are `SkillPerk` resources (`SimpleSkillPerk` = flag checked with `MinionResume.HasPerk`, `SkillAttributePerk` = attribute bonus). [code: AC/Database/Skill.cs; AC/Database/SkillAttributePerk.cs]
- Morale = attribute `QualityOfLife` vs `QualityOfLifeExpectation`; each mastered (not granted) skill adds `tier + 1` expectation. `QualityOfLifeNeed.Sim4000ms` turns the gap into a `StressDelta` modifier. Stress >= 60 = stressed, >= 100 = stress reaction (if the custom setting allows). [code: AC/MinionResume.cs UpdateExpectations; AC/QualityOfLifeNeed.cs; AC/StressMonitor.cs]
- **Threading:** `AmountInstance.BatchUpdate` computes `GetDelta()` (so `AttributeInstance.GetTotalValue` and every modifier read) and `SetValue` on JobManager worker threads; only `OnDelta`/`OnMaxValueReached` callbacks run on the main thread. Do not patch those getters with code that touches Unity objects. [code: AC/Klei.AI/AmountInstance.cs AmmountInstanceBatchUpdateDispatcher.RunItem]
- Schedules: `ScheduleManager.Instance`, `Schedule` (blocks of 24 per timetable), `ScheduleBlockType` (`Db.Get().ScheduleBlockTypes.Sleep/Eat/Work/Hygiene/Recreation`), `ScheduleGroup` (`Db.Get().ScheduleGroups`). Chores gate on them with the `IsScheduledTime` precondition; red alert overrides. A mod's own group id must never reach a save ("Schedules"). [code: AC/ScheduleManager.cs; AC/ChorePreconditions.cs IsScheduledTime]

## Where things live

| Type | File | Notes |
|---|---|---|
| `ModifierSet` / `EntityModifierSet` / `Db` | `AC/ModifierSet.cs`, `AC/EntityModifierSet.cs`, `AC/Db.cs` | `Db : EntityModifierSet : ModifierSet`. Holds `Attributes`, `Amounts`, `effects`, `traits`, `traitGroups`, `AttributeConverters`, `ChoreGroups`, `DuplicantStatusItems` |
| `Modifiers` | `AC/Klei.AI/Modifiers.cs` | component; `initialTraits`, `initialAmounts`, `initialAttributes` (ids) applied in `OnPrefabInit` |
| `Attribute`, `AttributeInstance`, `Attributes`, `AttributeModifier` | `AC/Klei.AI/Attribute.cs` etc. | |
| `Amount`, `AmountInstance`, `Amounts` | `AC/Klei.AI/Amount.cs` etc. | `Db.Get().Amounts.Stress.Lookup(go)` |
| `AttributeConverter(Instance)` | `AC/Klei.AI/AttributeConverter.cs`, `AttributeConverterInstance.cs`, `AC/Database/AttributeConverters.cs` | work speed from attribute: `multiplier * attribute + baseValue` |
| `AttributeLevels`, `AttributeLevel` | `AC/Klei.AI/AttributeLevels.cs` | trainable attribute experience |
| `Modifier`, `Effect`, `EffectInstance`, `Effects` | `AC/Klei.AI/Modifier.cs`, `Effect.cs`, `EffectInstance.cs`, `Effects.cs` | |
| `Trait`, `Traits`, `TraitGroup`, `TraitUtil` | `AC/Klei.AI/Trait.cs`, `Traits.cs`, `TraitGroup.cs`, `TraitUtil.cs` | |
| `TRAITS.TRAIT_CREATORS`, `DUPLICANTSTATS.*TRAITS` | `AC/TUNING/TRAITS.cs`, `AC/TUNING/DUPLICANTSTATS.cs` | creators run during `Db.Initialize` |
| `Skill`, `Skills`, `SkillGroup(s)`, `SkillPerk(s)` | `AC/Database/Skill.cs`, `Skills.cs`, `SkillGroup.cs`, `SkillGroups.cs`, `SkillPerk.cs`, `SkillPerks.cs`, `SimpleSkillPerk.cs`, `SkillAttributePerk.cs` | |
| `MinionResume` | `AC/MinionResume.cs` | per-dupe skills, experience, hats, aptitudes, morale modifiers |
| `Personalities` | `AC/Database/Personalities.cs` | loaded from a CSV asset (`Assets.instance.personalitiesFile`) incl. stress/joy trait per personality |
| `Schedule`, `ScheduleManager`, `ScheduleBlock`, `ScheduleBlockType`, `ScheduleGroups`, `Schedulable` | `AC/Schedule.cs`, `AC/ScheduleManager.cs`, `AC/ScheduleBlock.cs`, `AC/ScheduleBlockType.cs`, `AC/Database/ScheduleGroups.cs`, `AC/Database/ScheduleBlockTypes.cs`, `AC/Schedulable.cs` | |
| `StressMonitor`, `QualityOfLifeNeed` | `AC/StressMonitor.cs`, `AC/QualityOfLifeNeed.cs` | |

## Registration order inside `Db.Initialize`

`ModifierSet.Initialize`: `Attributes`, `BuildingAttributes`, `CritterAttributes`, `PlantAttributes`, `effects` (empty set), `traits`, `traitGroups`, `Amounts.Load()`, `AttributeConverters`, `LoadEffects()` (from the `modifiersFile` TextAsset plus hard-coded effects), fertility and moo-song modifiers. Then `EntityModifierSet`: `DuplicantStatusItems`, `ChoreGroups`, `LoadTraits()` (runs every `TRAITS.TRAIT_CREATORS` action). Then `Db`: Urges, Personalities, ..., `ScheduleBlockTypes`, `ScheduleGroups`, ..., `SkillPerks`, `SkillGroups`, `Skills`, ..., `ChoreTypes`, ... [code: AC/ModifierSet.cs Initialize; AC/EntityModifierSet.cs; AC/Db.cs Initialize]

Practical rule: add your effects, traits, skills and perks in a Harmony **postfix on `Db.Initialize`** (everything they reference exists by then), or postfix the specific set's constructor using `__instance`. See project-setup-and-harmony.md for patch timing. [inferred from the order above]

## Attributes and modifiers

- `new AttributeModifier(string attribute_id, float value, string description = null, bool is_multiplier = false, bool uiOnly = false, bool is_readonly = true)`; overloads take `Func<string>` for name/description. `description` is the text shown as the modifier's source in tooltips. `uiOnly` modifiers are excluded from `GetTotalValue`. `SetValue` works only on non-readonly modifiers. [code: AC/Klei.AI/AttributeModifier.cs]
- `Attributes.Add(AttributeModifier)` / `Remove(...)` find the instance by id and **silently do nothing** if the entity does not have that attribute. `Attributes.Add(Attribute)` creates the instance if missing. `GetValue(id)` logs an error and returns 0 for a missing attribute. [code: AC/Klei.AI/Attributes.cs]
- Read: `go.GetAttributes().Get(Db.Get().Attributes.Athletics).GetTotalValue()` or `Db.Get().Attributes.Athletics.Lookup(go)`. Duplicant attribute ids include Construction, Digging, Machinery, Athletics, Learning, Cooking, Caring, Strength, Art, Botanist, Ranching, ..., QualityOfLife, QualityOfLifeExpectation, DecorExpectation, FoodExpectation, AirConsumptionRate, CarryAmount, RadiationResistance (see `AC/Database/Attributes.cs` for the full list).
- Amount delta attribute ids are `<AmountId>Delta`, e.g. `"StressDelta"`, `Db.Get().Amounts.Stress.deltaAttribute.Id`. Values are per second: `-1f/600f` = -1 per cycle. In the modifiers file, `Units.PerDay` values are multiplied by 1/600 (`ModifierSet.ConvertValue`). [code: AC/Database/Amounts.cs CreateAmount; AC/ModifierSet.cs ConvertValue]
- Amount ids: Stamina, Calories, ImmuneLevel, Breath, Stress, Toxicity, Bladder, Decor, RadiationBalance, Bionic*, Temperature, HitPoints, Maturity, Age, Fertility, Incubation, Wildness, ScaleGrowth, MilkProduction, Rot, ... (`AC/Database/Amounts.cs`).
- `AmountInstance.SetValue` clamps to [min, max]; `ApplyDelta(delta)` also fires `OnDelta` and `OnMaxValueReached`. Amounts are ticked by `SimAndRenderScheduler`'s batch updater for `ISim200ms` (`AmountInstance.BatchUpdate`, batches of 512 per job). [code: AC/Klei.AI/AmountInstance.cs; FINDINGS.md sec. 5, 744825]
- Multipliers scale the magnitude of the flat sum (`total = sum(flat) + |sum(flat)| * sum(multipliers)`), so their sign
  is not "more of the same": on a negative delta (rot -0.5/s) a +0.15 multiplier gives -0.425 (slower decay) and -0.15
  gives -0.575 (faster). A "+15 %" meant to speed a decay slows it (PITFALLS #216). [code: AC/Klei.AI/AttributeInstance.cs]
- `AttributeInstance.Add(modifier)` has no duplicate check (adding twice counts twice); `Remove` removes the first match.
  `GetTotalValue()` is computed on every call (no cache), so `SetValue` on a modifier built with `is_readonly: false`
  takes effect at once (it asserts on a read-only one). `AttributeInstance.Modifiers` is an `ArrayRef<AttributeModifier>`,
  not a `List`. [code: AC/Klei.AI/AttributeInstance.cs:188-211]
- Some owners rebuild their modifiers: `Rottable.Instance.RefreshModifiers` clears `rotAmountInstance.deltaAttribute`
  and re-adds refrigeration (-0.7 / -0.2 / 0) and atmosphere (-1 / -0.3 / 0) every SIM_1000ms, so a modifier a mod adds
  there is wiped within a second; Preserving Spice adds +0.5 flat on attribute "RotDelta", so spiced refrigerated food
  in a sterile atmosphere has a positive delta. [code: AC/Rottable.cs:137-190, AC/Database/Spices.cs]
  `RefreshModifiers` also runs on entering Preserved. To keep a modifier there, do not patch the refresh: listen on the
  attribute instance. `AttributeInstance.Add`, `Remove` and `ClearModifiers` (the latter only when the list was not
  empty) call the instance's public `System.Action OnDirty` synchronously after the list changed, so a listener
  (`delta.OnDirty = (Action)Delegate.Combine(delta.OnDirty, mine)`) that re-adds the modifier when it is missing
  survives every refresh; check presence first, since your own `Add` calls `OnDirty` again. Order does not matter:
  multipliers are summed. Remove the listener with `Delegate.Remove` when done. Measured with a +0.15 multiplier (the test mod
  Pantry, oxygen, 28 C): powered fridge -0.5 -> -0.425/s, Ration Box -1.0 -> -0.85/s; the tooltip shows the modifier's
  own line next to "Refrigerated" and "Normal Atmosphere". The listener is not saved; re-attach after a load (stored
  items get no storage event then, storage-conduits-conveyor.md "Events to subscribe to"). The performance mod's RotSkip gives an item
  whose Rot delta has an `OnDirty` listener (or an unexpected modifier) the game's refresh instead of skipping it, with no
  stand-down; a Harmony patch on the refresh path stands RotSkip down for the session (PITFALLS #232, #241).
  [code: AC/Klei.AI/AttributeInstance.cs:188-222; seen: test batch 15]
- Building attributes work the same way: `Generator.WattageRating = def.GeneratorWattageRating * max(1 +
  GeneratorOutput / 100, 0)` (power-and-automation.md "Generators"). Duplicants also carry a `GeneratorOutput`
  attribute (BaseMinionConfig list) that nothing reads.
- `AmountInstance.paused` setter is broken: it assigns `_paused = paused` (the old value), so setting it never pauses; use `Deactivate()`/`Activate()` directly. [code: AC/Klei.AI/AmountInstance.cs paused]

## Effects

`Effect` ctor (main overload): `Effect(string id, string name, string description, float duration, bool show_in_ui, bool trigger_floating_text, bool is_bad, Emote emote = null, float emote_cooldown = -1f, float max_initial_delay = 0f, string stompGroup = null, string custom_icon = "")`. Other overloads add `string[] immunityEffects`, `showStatusInWorld`, or an emote anim name. `duration <= 0` means permanent until removed. Optional `effect.tag` is added to the KPrefabID while active. [code: AC/Klei.AI/Effect.cs]

`Effects.Add(Effect, bool should_save)` in order: returns null if the target has an immunity (`AddImmunity`) or a trait lists the effect in `ignoredEffects`; applies stomp groups (a higher `stompPriority` in the same `stompGroup` blocks the new one; equal or lower ones are removed); creates an `EffectInstance`, adds the modifiers, registers for expiry if `duration > 0`, adds `effect.tag`, triggers `GameHashes.EffectAdded`; finally resets `timeRemaining = duration` (also for an already-active effect). Expiry is checked in `Sim1000ms`. `Remove` triggers `EffectRemoved`. Only effects added with `should_save = true` are written to the save, by id; on load unknown ids are skipped. [code: AC/Klei.AI/Effects.cs]

```csharp
[HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
static class Db_Initialize_Patch {
    static void Postfix(Db __instance) {
        var fx = new Klei.AI.Effect("MyMod_Caffeinated", "Caffeinated", "Works faster, sleeps worse.",
            duration: 600f, show_in_ui: true, trigger_floating_text: true, is_bad: false);
        fx.Add(new Klei.AI.AttributeModifier(__instance.Attributes.Athletics.Id, 2f, "Caffeinated"));
        fx.Add(new Klei.AI.AttributeModifier(__instance.Amounts.Stamina.deltaAttribute.Id, -1f / 600f, "Caffeinated"));
        __instance.effects.Add(fx);
    }
}
// later, main thread:
dupe.GetComponent<Klei.AI.Effects>()?.Add("MyMod_Caffeinated", true);
```

Gotchas: `Effects.Remove(string id)` does not remove `effect.tag` (the `HashedString`/`Effect` overloads do), so prefer `Remove(effect)`. `Effects.Add(string id, ...)` with an unknown id logs "Could not find" and then dereferences null. [code: AC/Klei.AI/Effects.cs Remove(string); FP/ResourceSet.cs Get]

Effect names in the UI come from the strings you pass; effects loaded from the modifiers file use `STRINGS.DUPLICANTS.MODIFIERS.<ID>.NAME/TOOLTIP`. [code: AC/ModifierSet.cs LoadEffects]

- The modifiers file is a CSV `TextAsset` in `resources.assets` (Duration in cycles); room, decor and tinker effect
  values live there, not in code (rooms-plants-critters.md "Room effects, bonuses and lifecycle").
- Stomp groups measured in game (the test mod's MoreRooms, U60-763612): an effect of equal priority in the same group
  replaced the old one (Gallery replaced RoomPark, Private Washroom replaced RoomBathroom); a higher-priority one present
  (RoomNatureReserve, 1) made `Add` refuse the new one (Gallery, 0). [code: AC/Klei.AI/Effects.cs:187-194]
- Removing the mod: `Effects.OnDeserialized` skips saved effect ids `Db.Get().effects.Exists` does not know, so a mod
  effect on a Duplicant disappears cleanly [code: AC/Klei.AI/Effects.cs:75-88].

## Work efficiency boosts (U60)

- `Workable.GetEfficiencyMultiplier` adds +0.10 in a Laboratory when the workable has the `ScienceBuilding` constraint
  tag (`useLaboratoryEfficiencyBonus`), `LIGHT_WORK_EFFICIENCY_BONUS` (0.15) when lit, and `GetTotalEfficiencyBoost()`.
  [code: AC/Workable.cs:401-484]
- `Workable.AddEfficiencyBoost(int providerID, string providerName, float value)` / `RemoveEfficiencyBoost(providerID)`
  (new in U60): a generic, **unsaved** additive bonus; a duplicate provider id asserts. Used by
  `SupportBuildingBoost_ResearchSpeed` (+0.05 per Research Archives, stacking). [code: AC/Workable.cs:839-859]
- U60 support buildings (`Database.SupportBuildingBoosts`): Workshop / Forge / Kitchen Tools multiply recipe time of
  compatible `ComplexFabricator`s by 0.85 (`ComplexFabricator.AddSpeedModifier`, non-stacking); receptors are listed by
  `AddCompatibleReceptorTag(prefabId)` in each fabricator config [reported: MoreRooms findings].
- Bionic boosters (attribute modifiers plus extra perks while installed, 0 W in U60): robots-bionics-and-remote-work.md.

## Traits

- `Trait(id, name, description, float rating, bool should_save, ChoreGroup[] disallowed_chore_groups, bool positive_trait, bool is_valid_starter_trait[, requiredDlcIds, forbiddenDlcIds])`; fields `OnAddTrait` (`Action<GameObject>`), `ignoredEffects` (`AddIgnoredEffects`), `disabledChoreGroups`, `TooltipCB`, `ExtendedTooltip`. `Db.Get().CreateTrait(...)` constructs, adds to `traits` and to a `TraitGroup` (default "Default"). [code: AC/Klei.AI/Trait.cs; AC/ModifierSet.cs CreateTrait]
- `TraitUtil` helpers return `System.Action` creators: `CreateAttributeEffectTrait`, `CreateDisabledTaskTrait`, `CreateEffectModifierTrait` (ignored effects), `CreateComponentTrait<T>`, `CreateSkillGrantingTrait`, `CreateNamedTrait`, `CreateTrait(..., Action<GameObject> on_add, ...)`. Invoke the returned action yourself (vanilla runs them from `TRAITS.TRAIT_CREATORS` during `LoadTraits`). [code: AC/Klei.AI/TraitUtil.cs; AC/TUNING/TRAITS.cs]
- `Traits.Add(trait)`: asserts the object is initialized (use `Modifiers.initialTraits` on prefabs instead), stores the id if `ShouldSave`, applies modifiers, `Trait.AddTo` disables chore groups through `ChoreConsumer.SetPermittedByTraits`, then calls `OnAddTrait`. On load `Traits.OnSpawn` re-adds saved ids that exist and match the DLC, so `OnAddTrait` runs again every load. `Traits.Remove` reverses modifiers and chore groups but has no hook to undo `OnAddTrait`. [code: AC/Klei.AI/Traits.cs; AC/Klei.AI/Trait.cs AddTo/RemoveFrom]
- New-dupe trait rolls use the `TUNING.DUPLICANTSTATS` lists (`GOODTRAITS`, `BADTRAITS`, `CONGENITALTRAITS`, `STRESSTRAITS`, `JOYTRAITS`, `GENESHUFFLERTRAITS`, `NEEDTRAITS`, `SPECIALTRAITS`, bionic lists) of `TraitVal { id, statBonus, impact, rarity, mutuallyExclusiveTraits, mutuallyExclusiveAptitudes, doNotGenerateTrait, requiredDlcIds, forbiddenDlcIds }`. Adding to `Db.Get().traits` alone does not make a trait roll. [code: AC/TUNING/DUPLICANTSTATS.cs] How the rolls work: "Duplicant generation" below; traits given later by the Neural Vacillator: "Neural Vacillator" below.
- The `Chatty` component (adds `GameTags.AlwaysConverse`, gives `PleasantConversation` to its partners) is **inert in
  vanilla**: it subscribes to event -594200555 and casts the data to `MinionIdentity`, but `ConversationManager` sends a
  `StartedTalkingEvent` struct there, so the cast is always null and no tag is ever added. A mod that "fixes" the cast
  changes morale balance (Fast Track's MiscOpts did). [code: AC/Chatty.cs OnStartedTalking, AC/ConversationManager.cs,
  744825 and U60-763325]

## Duplicant generation (`MinionStartingStats`)

Read in U60-763325 (signatures identical in 763612) for the test mod's DupeGeneration, which ran in game on 2026-11-18 (start
screen and Printing Pod cards, an embarked colony) [code: AC/MinionStartingStats.cs, AC/TUNING/DUPLICANTSTATS.cs,
AC/BionicUpgradeComponentConfig.cs, AC/BionicUpgradesMonitor.cs, AC/Database/Personalities.cs]. The screens that show
the cards: ui-hud-overlays-and-game-screens.md "Duplicant selection screens".
- A card's data is a `MinionStartingStats`: `Traits` (`List<Trait>`; index 0 is the model's base trait,
  `BaseMinionConfig.GetMinionBaseTraitIDForModel(model)`), `stressTrait` and `joyTrait` (separate from `Traits`),
  `skillAptitudes` (`Dictionary<SkillGroup,float>`, value `DUPLICANTSTATS.APTITUDE_BONUS` = 1), `StartingLevels`
  (attribute id -> level), `personality`, `Name`, `voiceIdx`, `overrideOutfitID`. `Apply(go)` writes them through
  `Traits.Add`, `MinionResume.SetAptitude` and `AttributeLevels.SetLevel`, so editing these fields before printing gives
  an ordinary Duplicant with nothing extra in the save. Nothing re-reads `personality.stresstrait/joyTrait` after
  generation.
- `GenerateStats`: aptitudes, then traits (which return `statDelta`), then `GenerateAttributes(statDelta,
  disabledChoreGroups)`.
- `GenerateAptitudes`: ordinary Duplicants get `Random.Range(1, 4)` = 1-3 groups with `allowAsAptitude`, the guaranteed
  (filter) one first; Bionic Duplicants get none.
- `GenerateTraits`: start screen = 1 good + 1 bad (starter rarity window `rarityBalance-1..+1`, only
  `Trait.ValidStarterTrait`); Printing Pod = a `(good, bad)` pair from the shuffled
  `DUPLICANTSTATS.POD_TRAIT_CONFIGURATIONS_DECK` (a static deck shared by all rolls). Negative-trait rarity comes from
  the static `rarityDeckActive`. Skipped: wrong DLC (`Game.IsCorrectDlcActiveForCurrentSave(TraitVal)`),
  `doNotGenerateTrait`, `mutuallyExclusiveAptitudes` vs the rolled interests, `mutuallyExclusiveTraits` either way
  (`AreTraitsMutuallyExclusive`, which checks the GOOD/BAD/CONGENITAL/SPECIAL lists), and at the start screen
  `ARCHETYPE_TRAIT_EXCLUSIONS[guaranteedAptitudeID]`. A personality's `congenitaltrait` is added first. Bionic: returns
  early with one `BIONICBUGTRAITS` (negative) and one `BIONICUPGRADETRAITS` (positive; filtered by
  `ARCHETYPE_BIONIC_TRAIT_COMPATIBILITY` when a filter is set), no starter-validity check.
- `TraitVal.statBonus`: bad traits +1..+5 points, some good traits -4. `GenerateAttributes(pointsDelta, disabled)`
  (private): every `ALL_ATTRIBUTES` id starts at 0 (only if missing: clear `StartingLevels` before calling it again);
  each interest's `relevantAttributes` get `APTITUDE_ATTRIBUTE_BONUSES[count-1]` = {7, 3, 1} for 1/2/3 interests; then
  `pointsDelta` (only if > 0) single points go to a random interest each (`list2[0]`: throws with no interests); then, if
  the first disabled chore group's attribute is the highest, it is swapped with the first other attribute. Calling it
  (publicized) is the exact way to re-derive attributes after editing interests or traits.
- The swap at the end of `GenerateAttributes` keeps the total of all levels: the disabled chore's attribute takes the
  first other `ALL_ATTRIBUTES` entry's value −1 (if > 0) and that entry (always `Strength`: no disabled-chore trait
  disables a Strength group) takes the highest value +1. So a vanilla roll can have levels on an attribute no interest
  raises (e.g. Scaredy-Cat, Combat = Digging, with Digging highest) and an interest's level below its 7/3/1 base. A
  model that prices levels per interest has to fold that back (the test mod: total kept, put back on the interests) [code:
  AC/MinionStartingStats.cs:502-538; read 2026-11-23, not run].
- Edited cards beyond the generator's limits are safe for `Apply`: `Klei.AI.Traits.Add` has no cap (`MAX_TRAITS` = 4 is
  checked only in `GenerateTraits`, and counts the base trait, so rolls have at most 4 real traits), `skillAptitudes`
  and `MinionResume.AptitudeBySkillGroup` are uncapped dictionaries, and only generation indexes
  `APTITUDE_ATTRIBUTE_BONUSES[count-1]`. Skill-granting traits (`TraitUtil.CreateSkillGrantingTrait`) grant their
  skill(s) in `OnAddTrait` (`MinionResume.GrantSkill`) when `ApplyTraits` adds them; the card preview has no
  `MinionResume`, so nothing is granted there. Both entry paths call `Apply`: `NewBaseScreen.SpawnMinions` and
  `Telepad.OnAcceptDelivery` -> `MinionStartingStats.Deliver`.
- The card (`CharacterContainer.SetInfoText`) lists only interests with a value > 0 and shows
  `StartingLevels[relevantAttributes[0]]` once per attribute; `OnNameChanged` (the game's pencil) writes the name into
  the shared `Personality` resource too, so to rename one card set only `stats.Name`. The outfit cycler's list is the
  card's `allAvailableClothingOutfits` (owned whole outfits); `RefreshOutfitSelector` writes `overrideOutfitID` from
  `outfitSelectorIndex` (-1 = no outfit) [code: AC/CharacterContainer.cs:283-306, 393-398, 624-712, 729-900].
- `DUPLICANTSTATS.BIONICUPGRADETRAITS` starts empty and is filled by
  `BionicUpgradeComponentConfig.CreateNewUpgradeComponent` (`"StartWith" + id`, DLC3) during prefab loading;
  `BionicUpgradesMonitor.SpawnAndInstallInitialUpgrade` installs only the first such trait a Bionic has.
- Stress and overjoyed reactions come only from the personality (CSV `StressTrait` / `JoyTrait`).
  `DUPLICANTSTATS.STRESSTRAITS` lacks `StressShocker` (the Bionic one, DLC3); `JOYTRAITS` lists `DataRainer` /
  `RoboDancer` with `requiredDlcIds = DLC3`. To know which reactions a model can have, collect them from
  `Db.Get().Personalities.GetAll(onlyEnabledMinions: true, false)` filtered by `personality.model`.
- `DUPLICANTSTATS.GetTraitVal(id)` returns `INVALID_TRAIT_VAL` for ids not in SPECIAL/GOOD/BAD/CONGENITAL (bionic
  traits, base traits).
- Not usable in the front end (main menu, before world generation): `Game.IsCorrectDlcActiveForCurrentSave` returns
  false while `Game.Instance == null` [code: AC/Game.cs:2242-2248], so `GenerateTraits` rejects every trait (and hits
  `Debug.Assert(SaveLoader.Instance != null)` at AC/MinionStartingStats.cs:290); `Personalities.GetAll` skips its DLC
  filter without a Game. A pre-worldgen Duplicant picker needs its own roll with an explicit DLC set (read 2026-11-21
  for a test mod design, nothing built).
- Measured (Monte Carlo of the code above with the real TraitVals, 2026-11-21): in "points" where a good trait costs its
  rarity (+4 for `GrantSkill_*`), a bad trait gives rarity + statBonus and the 2nd/3rd interest cost 1/3, a colony-start
  Duplicant is worth 7.1 on average (60 % exactly 7, 96 % 6-8) and a Printing Pod one 7.2 (sd 2.4); total starting
  attribute levels average 6.9 (start) and 7.6 (pod).
- **Spawning a Duplicant from code: the game's two paths differ in order.** Printing Pod: `Telepad.OnAcceptDelivery` ->
  `MinionStartingStats.Deliver(pos)`: `KInstantiate`, **`SetActive(true)` then `SetLocalPosition`** (so `OnSpawn` runs at
  the prefab's origin), `Apply`, `ApplyDefaultPersonalPriorities`; the Telepad then adds `startingSkillPoints` x
  `ForceAddSkillPoint`, the `NewCrewArrival` effect, the report entry and the Bionic battery. Sandbox/debug spawn
  (`SandboxSpawnerTool.SpawnMinion`, `NewBaseScreen.SpawnMinions`): `KInstantiate`, `ApplyDefaultPersonalPriorities`,
  **`SetLocalPosition` then `SetActive(true)`**, `new MinionStartingStats(model, false).Apply(go)`,
  `GetMyWorld().SetDupeVisited()`. A mod should use the sandbox order and add skill points itself; `MasterSkill` without
  points leaves negative available points and raised morale expectations. Each extra Duplicant cost ~23 MB of RAM on a
  large colony. [code: AC/SandboxSpawnerTool.cs:89-92, AC/MinionStartingStats.cs Deliver, 763796; measured:
  reports/g0b-results.md §1, U60-763325]

## Personalities

[code: AC/Database/Personalities.cs, AC/Personality.cs, AC/MinionIdentity.cs, AC/Grave.cs; read for a planned the test mod
feature, nothing built]
- The vanilla list is the CSV TextAsset `Personalities` (`Assets.instance.personalitiesFile`, in sharedassets0), read
  by the `Database.Personalities` constructor through `AsyncCsvLoader<PersonalityLoader, PersonalityInfo>`; columns map
  to `PersonalityInfo` fields by name and unknown columns are ignored. The CSV's `Trait1`, `Trait2` and `Disabled`
  columns have no field: **per-personality starting traits are not used in this build** (traits and interests come
  from `MinionStartingStats`, above).
- Fields read: Name, Gender, Model (`Minion` / `BionicMinion`), RequiredDlcId, PersonalityType, StressTrait, JoyTrait,
  StickerType, CongenitalTrait, HeadShape, Mouth, SpeechMouth, Neck, Eyes, Hair, Body, Belt, Cuff, Foot, Hand, Pelvis,
  Leg, Leg_Skin, Arm_Skin, ValidStarter, Grave. Strings: `STRINGS.DUPLICANTS.PERSONALITIES.<NAME>.NAME` / `.DESC`
  (`{0}` in DESC is replaced by the name). Id = upper-cased Name.
- DLC gating: a row is added only if `RequiredDlcId` is empty, subscribed, or a cosmetic DLC id
  (`CONTENT_ONLY_DLC_IDS`); unsubscribed cosmetic rows are added with `Disabled = true`. `GetAll` also filters by
  `Game.IsDlcActiveForCurrentSave(requiredDlcId)`.
- `personalityType` is stored but not read by game logic. `graveStone` picks an anim in `gravestone_kanim` (with a
  fallback); `GetMiniIcon()` uses sprite `dreamIcon_<Name>`, and a missing sprite gives a blank icon, no crash.
  Congenital traits are used only by DLC story Duplicants (Freyja `FrostProof`, Kai `GrantSkill_Swimming2`, Minnow).
  Bionic personalities (Chip, Edwiredo, Gizmo, Sonyar, Steela, Ulti; DLC3) use the same accessories (stress
  `StressShocker`, joy `DataRainer` / `RoboDancer`, suit parts `_005`).
- The save stores `MinionIdentity.personalityResourceId` (HashedString of the id) and `nameStringKey`; the display name
  is the separate serialized string `MinionIdentity.name`.
- Registering one from a mod (not built): postfix the `Database.Personalities` constructor with `Add(new Personality(id,
  name, gender, ptype, stress, joy, sticker, congenital, headShape, mouth, neck, eyes, hair, body, belt, cuff, foot, hand,
  pelvis, leg, arm_skin, leg_skin, desc, isStartingMinion, graveStone, model, speechMouth) { requiredDlcId = ... })` plus
  `Strings.Add` for NAME and DESC. **A save that names a personality the game no longer has opens the crash screen**
  (save-load-and-serialization.md "What happens when a mod is removed"); how the look is drawn and new art:
  kanim-data-and-loading-screen.md "How a Duplicant's look is assembled".
- Built in the test mod's HairstyleContent (2026-11-20, compiled, not run): a `Db.Initialize` postfix adding to
  `Db.Get().Personalities` works too (nothing reads the list during `Db.Initialize` after the constructor).
  Personalities are **not** in `Db.ResourceTable` (`Personality` uses `Resource(id, name)`, no parent, and the set is not
  under `Root`); they are found by `IdHash` only, so no table entry is needed. `Personality.Disabled` is the switch the
  game itself uses to keep a personality out of `GetAll(onlyEnabledMinions: true)` (pod, new-colony screen, Duplicant
  browser, `UIDupeRandomizer`), and it can be flipped at run time; `FullBodyUIMinionWidget` (no identity) still picks
  from all `resources`. `Unlocks.OnNewDupe` compares the live Duplicant count to the enabled personality count.
- The game trusts a personality's values: `MinionStartingStats.GenerateTraits` uses `Db.traits.Get(stresstrait)` and
  `.Get(joyTrait)` (error log = crash screen for an unknown id; `congenitaltrait` uses `TryGet`); an appearance number
  without an accessory sets `personality.hair` (etc.) to 0 and leaves the slot empty (`GenerateStats`), and no hair or
  mouth then throws in `MinionIdentity.OnSpawn`; a mouth needs a `cheek_<n>` in `head_swap_kanim`; `SpeechMonitor` uses
  `speech_mouth` > 0 to pick talking anims with suffix `_<n:000>`. Validate against the slots before adding one.
  [code: AC/MinionStartingStats.cs:66-232, AC/MinionIdentity.cs:193-203, AC/SpeechMonitor.cs:88-95]
- The vanilla `Personalities` constructor passes `Leg_Skin` into the `arm_skin` parameter and `Arm_Skin` into
  `leg_skin` (argument order swap) [code: AC/Database/Personalities.cs:84]; harmless while both columns are equal.

## Skills and perks

- `Skill(string id, string name, string description, int tier, string hat, string badge, string skillGroup, List<SkillPerk> perks = null, List<string> priorSkills = null, string requiredDuplicantModel = "Minion", string[] requiredDlcIds = null, string[] forbiddenDlcIds = null)`. Vanilla adds via the private `Skills.AddSkill`, which skips skills whose DLC is not subscribed; from a mod use `Db.Get().Skills.Add(skill)` (public `ResourceSet.Add`) after checking DLC yourself. `skillGroup` must be a `Db.Get().SkillGroups` id (Mining, Building, Farming, Ranching, Cooking, Art, Research, Rocketry, Suits, Hauling, Technicals, MedicalAid, Basekeeping, SwimmingSkills, BionicSkills); `hat`/`badge` are sprite/anim names. [code: AC/Database/Skill.cs; AC/Database/Skills.cs AddSkill; AC/Database/SkillGroups.cs]
- Perks: `SkillPerk(id, description, Action<MinionResume> OnApply, OnRemove, OnMinionsChanged, bool affectAll = false)`. `SimpleSkillPerk(id, description)` is a pure flag; `SkillAttributePerk(id, attributeId, bonus, modifierDesc, modifierCanStack = false)` adds an `AttributeModifier` on apply. Register with `Db.Get().SkillPerks.Add(perk)`. [code: AC/Database/SkillPerk.cs; SimpleSkillPerk.cs; SkillAttributePerk.cs; SkillPerks.cs]
- Checks: `MinionResume.HasPerk(SkillPerk | HashedString)` = additional granted perks or any mastered skill that gives it; static `MinionResume.AnyMinionHasPerk(perkId, worldId = -1)`. Gate a Workable with `requiredSkillPerk = MyPerk.Id` (adds `ChorePreconditions.HasSkillPerk` in `WorkChore`). [code: AC/MinionResume.cs HasPerk; AC/WorkChore.cs ctor]
- `MinionResume`: `MasterSkill(id)` (applies perks, updates morale expectation, triggers events), `UnmasterSkill`, `GrantSkill/UngrantSkill` (granted skills cost no point and add no expectation), `CanMasterSkill(GetSkillMasteryConditions(id))`, `AddExperience(float)`, `AddExperienceWithAptitude(groupId, amount, buildingMultiplier)`, `SetAptitude(groupId, value)`, `ApplyAdditionalSkillPerks(SkillPerk[])`. On spawn it drops mastered or granted skill ids that no longer exist in `Db.Get().Skills`. [code: AC/MinionResume.cs]
- Experience math (TUNING.SKILLS): passive `dt * PASSIVE_EXPERIENCE_PORTION (0.5)` every 200 ms; active from workables `amount * (1 + aptitude * 0.5 * buildingMultiplier) * ACTIVE_EXPERIENCE_PORTION`; skill points from `TARGET_SKILLS_EARNED = 15`, `TARGET_SKILLS_CYCLE = 250`, `EXPERIENCE_LEVEL_POWER = 1.44`. Attribute training is separate (`AttributeLevels.AddExperience`). [code: AC/MinionResume.cs Sim200ms, AddExperienceWithAptitude, CalculateTotalSkillPointsGained; AC/TUNING/SKILLS.cs]
- Attribute experience outside the converter path: `ManualGenerator.OnWorkTick` adds Athletics experience itself
  (`AttributeLevels.AddExperience(Athletics, dt, ALL_DAY_EXPERIENCE)`, 1.25 x dt) besides the Workable's
  MachinerySpeed converter; `StandardWorker.Work` passes `dt * GetEfficiencyMultiplier` to `WorkTick`. A Duplicant at a
  high Athletics level (an old colony) gained 0 experience in a test: compare experience ratios on low-level ones.
  [code: AC/ManualGenerator.cs:257-273, AC/StandardWorker.cs:232; seen: batch 9] A +25 % Athletics multiplier (the test mod's
  Gym) measured exactly: the same Duplicant (level 5-6), work driven tick by tick (0.2 s, paused), gained 365.6 per 60 s
  in the Gym against 292.5 outside, ratio 1.250 twice. Real Exercise runs over 40 s windows (295, 367, 443 per 60 s) were
  too noisy to compare: frame-wise accounting, and `GameClock.GetTime()` resolves only 0.125 s at cycle 2182 [seen:
  batch 13].
- Suit durability and the Exosuit Durability perk: durability is charged in `Durability.OnUnequipped` as `(now -
  TimeEquipped) * durabilityLossPerCycle` (Atmo/Jet/Lead -0.1, Oxygen Mask -0.2 per cycle) x the difficulty mod. The
  perk works by moving `TimeEquipped` forward 25 % in `Equipment.Unequip` before triggering unequip, but on the dock path
  (`SuitLocker.UnequipFrom` -> `Assignable.Unassign` -> `Equippable.Unassign` -> `Equipment.Unequip`) `Equipment.Unequip`
  calls `slot.Unassign()` first, which already fires the unequip event that charges durability: **the perk has no effect
  at a dock** (measured 0.9000 with and without it after one cycle). A prefix on `Equipment.Unequip` runs early enough
  (0.92 measured). A Duplicant's `Equipment` sits on its `MinionAssignablesProxy`; `Equipment.GetTargetGameObject()` is
  the Duplicant. While equipped, `Durability.GetDurability()` returns `durability - worn * durabilityLossPerCycle` with a
  negative rate, i.e. it reads **higher** the longer the suit is worn; only the unequipped value means anything
  (PITFALLS #205, #206). [code: AC/Durability.cs:128-135, AC/Equipment.cs:132-145, AC/SuitLocker.cs:657,
  AC/Equippable.cs:183; measured: batch 9]
- Chore group gating: `MinionResume.IsAbleToLearnSkill` refuses skills whose group's `choreGroupID` is disabled by a trait. [code: AC/MinionResume.cs IsAbleToLearnSkill]
- What blocks learning: `GetSkillMasteryConditions(id)` returns any of `SkillAptitude`, `StressWarning`, `UnableToLearn` (trait-disabled chore group), `NeedsSkillPoints`, `MissingPreviousSkill` (direct `priorSkills` only); `CanMasterSkill` fails only on the last three. `MasterSkill(id)` checks nothing itself: it adds the LearnSkill urge (hat chore), applies perks, updates morale and expectation modifiers, and triggers 540773776 on the Duplicant and -1523247426 on `Game`. `GetSkillMasteryConditions` allocates a list and an array per call (fine on events, not per frame). The skills screen uses the same checks (ui-hud-overlays-and-game-screens.md "Skills screen"). [code: AC/MinionResume.cs, AC/SkillWidget.cs]
- Skill points: `AvailableSkillpoints = TotalSkillPointsGained - SkillsMastered + GrantedSkillIDs.Count`; a granted skill (bionic booster, `GrantSkill`) counts as mastered and as granted, so granting leaves the free points unchanged. A point is gained only in `AddExperience`, when `totalExperienceGained` crosses `CalculateNextExperienceBar` and only if `isSpawned`; it calls the private `OnSkillPointGained()` (`Game.Instance.Trigger(1505456302, resume)`, `ShowNewSkillPointNotification()`, a "<name> earned a skill point!" PopFX and an `UpgradeFX`), once per call even if several points were gained. `ForceAddSkillPoint` / `ForceSetSkillPoints` (debug, old-save migration) do not call it. Nor does a skill reset: `MinionResume.ResetSkillLevels(bool returnSkillPoints = true)` only calls `UnmasterSkill` for each mastered, non-granted skill (the parameter is unused); the points come back implicitly through the formula above, with no `OnSkillPointGained`, no event 1505456302 and no notification. Code that spends points when they are gained must also handle a reset (PITFALLS.md #117). [code: AC/MinionResume.cs ResetSkillLevels, UnmasterSkill]
- `ShowNewSkillPointNotification` posts the "earned a skill point" `ManagementMenuNotification` only when `AvailableSkillpoints == 1` (also from `OnSpawn`), keeps it in the private `lastSkillNotification` and overwrites that field without removing an older one; `MasterSkill` removes it when free points reach 0. A Harmony prefix on `OnSkillPointGained` that spends the point therefore also suppresses the vanilla notification [code: AC/MinionResume.cs; technique used by the test mod (SkillQueue), ran in game 2026-11-18; a Skill Scrubber reset also unlearns prerequisites, PITFALLS #142].
- Bionic Duplicants use the same `MinionResume` and points; their tree is the skills with `requiredDuplicantModel == GameTags.Minions.Models.Bionic.Name` (DLC3), standard skills have `"Minion"`. `MinionIdentity.model` / `StoredMinionIdentity.model` hold the model tag. `BaseMinionConfig.BaseMinion(Tag, string[], string[], AttributeModifier[])` builds both Duplicant prefabs (`MinionConfig`, `BionicMinionConfig`), so a postfix there reaches every model. Per-Duplicant mod data across `MinionStorage`: save-load-and-serialization.md "Duplicants in MinionStorage". [code: AC/Database/Skill.cs, AC/MinionIdentity.cs, AC/BaseMinionConfig.cs]

### Sketch: a trait, a perk and a skill (mod code, not run in game)

```csharp
using Database; using Klei.AI;

[HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
static class MyContent {
    public static SkillPerk CanPolish;
    static void Postfix(Db __instance) {
        // Trait: +2 Athletics, cannot do Art. Strings via Strings.Add / LocString in real code.
        var trait = __instance.CreateTrait("MyMod_Sprinter", "Sprinter", "Runs fast, hates art.",
            null, should_save: true, new[] { __instance.ChoreGroups.Art },
            positive_trait: true, is_valid_starter_trait: true);
        trait.Add(new AttributeModifier(__instance.Attributes.Athletics.Id, 2f, "Sprinter"));

        // Perk used as a flag, e.g. Workable.requiredSkillPerk = CanPolish.Id
        CanPolish = __instance.SkillPerks.Add(new SimpleSkillPerk("MyMod_CanPolish", "Can polish"));

        // Tier-1 Basekeeping skill after Basekeeping1 (check the id in AC/Database/Skills.cs)
        __instance.Skills.Add(new Skill("MyMod_Polisher", "Polisher", "Polishes things.", 1,
            "hat_role_basekeeping1", "skillbadge_role_basekeeping1", __instance.SkillGroups.Basekeeping.Id,
            new List<SkillPerk> { CanPolish }, new List<string> { "Basekeeping1" }));
    }
}
```

`Basekeeping1` (tier 0) and its hat/badge names exist in `AC/Database/Skills.cs`; reusing them only borrows the art. To make the trait roll on new dupes also append a `DUPLICANTSTATS.TraitVal` to `GOODTRAITS` (timing not verified).

## Stress and morale

- Stress is the amount `Stress` (0-100, `Units.Flat`). `StressMonitor` (a `GameStateMachine`) reports every `StressDelta` modifier to the daily report each update, enters `stressed` at >= 60 (status item, concern emote, `GameHashes.Stressed`) and `stressed.tier2` at >= 100 when the custom game setting `StressBreaks` is at its default (triggers `GameHashes.StressedHadEnough`; the stress-reaction chores listen elsewhere [inferred, not traced]). `ReportStress` asserts that no stress modifier is a multiplier. [code: AC/StressMonitor.cs]
- Morale: `QualityOfLifeNeed.Sim4000ms` compares `QualityOfLife` with `QualityOfLifeExpectation`. Below expectation: stress delta penalty `min(gap * k, cap)`; above: bonus `max(-gap * -1/60, -1/30)` per second; equal: -1/120. Defaults k = 0.004166667, cap = 1/24; Easy, Hard, VeryHard change both; Morale setting "Disabled" removes the modifier. `skipUpdate` freezes it. [code: AC/QualityOfLifeNeed.cs]
- Raise morale from a mod: add an `AttributeModifier` on `Db.Get().Attributes.QualityOfLife.Id` (via an effect, trait or perk). Raise expectations on `QualityOfLifeExpectation`. Skills add `tier + 1` expectation per mastered, non-granted skill and +aptitude morale for skills in an interest group (`MinionResume.UpdateExpectations/UpdateMorale`). `BelowMoraleExpectation(skill)` is true when `expectation + skill.GetMoraleExpectation() <= morale (+1 with aptitude)`, i.e. when the dupe can afford the skill; when false, `GetSkillMasteryConditions` adds `StressWarning`, which is **only a warning**: `CanMasterSkill` does not block on it, so vanilla lets the player learn into a morale deficit (see "Skills and perks"). [code: AC/MinionResume.cs UpdateExpectations, UpdateMorale, BelowMoraleExpectation, CanMasterSkill]

## Schedules

- `ScheduleManager.Instance.GetSchedule(Schedulable)`, `GetSchedules()`, `AddSchedule(List<ScheduleGroup>, name, alarmOn)`, `DuplicateSchedule`, `DeleteSchedule`, `IsAllowed(schedulable, blockType)`, static `GetCurrentHour()` (0-23 from `GameClock.GetCurrentCycleAsPercentage()`). `ScheduleManager` ticks in `Sim33ms`. [code: AC/ScheduleManager.cs]
- `Schedule`: list of `ScheduleBlock` (name + `GroupId`), 24 per timetable, multiple timetables (`AddTimetable`, `progressTimetableIdx`); `GetCurrentScheduleBlock()`, `SetBlockGroup(idx, group)`, `Assign/Unassign(Schedulable)`. `ScheduleBlock.IsAllowed(type)` checks the group's `allowedTypes`. [code: AC/Schedule.cs; AC/ScheduleBlock.cs]
- Groups (`Db.Get().ScheduleGroups`): Hygene (sic; allows Hygiene+Work), Worktime (Work), Recreation (Hygiene, Eat, Recreation, Work), Sleep (Sleep); default segments must sum to 24, asserted in the `ScheduleGroups` constructor only. [code: AC/Database/ScheduleGroups.cs]
- `Schedulable.IsAllowed(type)` returns true on red alert. The `IsScheduledTime` precondition reads `ChoreConsumerState.scheduleBlock` (refreshed at the start of each `FindNextChore`) and also passes on red alert. Events: `ScheduleChanged`, `ScheduleBlocksTick`, `ScheduleBlocksChanged` on the Schedulable. [code: AC/Schedulable.cs; AC/ChorePreconditions.cs IsScheduledTime; AC/ChoreConsumerState.cs Refresh]
- `IsScheduledTime` passes when the consumer has no schedule block (`scheduleBlock?.IsAllowed(type) ?? true`): robots
  and Remote Workers pass every shift check. Add `ChorePreconditions.instance.IsMinion` to errands meant for Duplicants
  only (PITFALLS #252). [code: AC/ChorePreconditions.cs]
- Downtime morale (`RecreationTimeMonitor`) counts only blocks whose `GroupId == ScheduleGroups.Recreation.Id`.
- A Duplicant whose schedule turns to Sleep while it stands idle starts `Sleep` at once, on the floor if it has no bed
  [seen: batch 10].
- Body needs still interrupt a shift's errand: on a Manual Generator in an Exercise block (the test mod, a Work-type block),
  a full bladder took the Duplicant off the wheel after 5.5 s (Pee), to an Outhouse in the next room (bladder 100 % ->
  1.7 %) and back on the errand at 23.9 s [seen: batch 13].

### Adding a shift (block type and group)

[code: AC/Schedule.cs Tick, AC/ScheduleBlockButton.cs, AC/Database/ScheduleGroups.cs, AC/Database/ScheduleBlockTypes.cs,
FP/Resource.cs, AC/ScheduleScreenEntry.cs, AC/ScheduleManager.cs, AC/ScheduleBlock.cs, AC/Db.cs; read for the test mod
GymSchedule, which ran in game (batch 11a)]
- A block's group is found **from its allowed types, not its id**, in `Schedule.Tick` (the shift alarm:
  `FindGroupForScheduleTypes(block.allowed_types).alarm`, no null check) and `ScheduleBlockButton.SetBlockTypes`
  (colour, tooltip). A new group whose allowed types equal an existing group's is drawn and announced as that group, and
  `Schedulable.OnScheduleBlocksChanged` does not fire between the two: a new shift needs its own `ScheduleBlockType`
  (PITFALLS #253).
- `new ScheduleBlockType(id, set, name, desc, color)` registers itself through the `Resource` constructor (vanilla's
  `ScheduleBlockTypes` constructor also calls `Add`, so each vanilla type is in `resources` twice; harmless).
  `ScheduleGroups.Add(id, defaultSegments, name, description, uiColor, notificationTooltip, allowedTypes, alarm)` adds to
  `allGroups` and the resource set; a group added in a constructor postfix escapes the 24-segment assert, and with
  `defaultSegments = 0` the default, new, reset and Bionic schedules (built from `allGroups`) are unchanged. Db order:
  `ScheduleBlockTypes`, `ScheduleGroups`, then `RoomTypes`, later `ChoreTypes`.
- `ScheduleScreenEntry.RefreshStatus` warns "Scheduling Issues (n)" / "No {type} shifts allotted" for every block type
  with zero blocks, so a new type shows on every schedule unless a postfix recounts `blockTypeCounts` and rewrites
  `noteEntryRight` and its tooltip.
- The U60 schedule screen has four hard-coded paint buttons (`PaintButtonBathtime/Worktime/Recreation/Sleep`,
  `HierarchyReferences` "Icon" and "Label"); `ConfigPaintButton(button, group, sprite)` wires any button into
  `paintButtons`, `RefreshPaintButtons` and `PaintBlock` (which paints `ScheduleScreen.Instance.SelectedPaint`, a group
  id). A fifth button fits the row at 2560x1440 (five of 177.6 px in a 905.8 px row) [measured: batch 11a]. Work's icon is
  the Manual Generator's UI sprite; `Db.Get().Attributes.Athletics.uiFullColourSprite` is "mod_athletics"
  (`Assets.GetSprite` returns null silently for a missing name). Block buttons' tooltip is the group name only.
- A shift that prefers some errands but falls back on work: recreation buildings make
  `WorkChore(..., ChoreTypes.Relax, schedule_block: Recreation, allow_prioritization: false, priority_class:
  PriorityClass.high)`, and chore choice compares the priority class first, so in a block allowing {Recreation, Work}
  they win over work errands (duplicants-brains-chores.md "Priorities").
- **A mod's group id in a save breaks the colony without the mod.** `ScheduleBlock` saves `name` and `_groupId`;
  nothing checks the id until `ScheduleManager.OnSpawn` reads `allowed_types` of every block: `ScheduleGroups.Get`
  logs `Debug.LogError` (crash screen) and returns null, `FindGroupForScheduleTypes(null)` throws in
  `AreScheduleTypesIdentical`, and the rest of `OnSpawn` (assigning Duplicants, subscribing to new ones) is skipped;
  `Schedule.Tick` hits the same path every in-game hour. Its repair loop only helps blocks of a known group, and indexes
  the 24-entry default list with the absolute block index, so a block in a second timetable would throw too
  (PITFALLS #250). Save-swap design (the test mod's GymSchedule): put Work in the mod's blocks while the save body is written
  (a `SaveLoader.PrepSaveFile` prefix to a `Game.Save(BinaryWriter)` finalizer, not a patch on
  `SaveLoader.Save(BinaryWriter)`: save-load-and-serialization.md "Hooking the save body", PITFALLS #242), keep (schedule, timetable, hour) in a `[Serialize]` component on the SaveGame object,
  restore in a `ScheduleManager.OnSpawn` prefix. Measured: 10 mod hours over 3 schedules (one with a second, rotated
  timetable) matched hour for hour after a save and an in-session reload; without the mod the same save loaded them as
  Work with every Duplicant assigned and no schedule error [measured: batch 11a].

## Neural Vacillator (`GeneShuffler`): traits from a machine

[code: AC/GeneShufflerConfig.cs, AC/GeneShuffler.cs, AC/GeneShufflerSideScreen.cs, AC/TUNING/DUPLICANTSTATS.cs,
AC/SpaceDestination.cs, AC/ArtifactAnalysisStationWorkable.cs; read for the test mod's BuildableVacillator, which ran in game
(batch 11a)]
- `GeneShufflerConfig` is an `IEntityConfig` (`CreatePlacedEntity`, 4x3, Unobtanium 2000 kg, `GameTags.Gravitas`,
  `NotRoomAssignable`), not a building: `Operational`, `Notifier`, `GeneShuffler` (a `Workable`), lore, `Ownable` (slot
  `AssignableSlots.GeneShuffler`, `showInUI = false`), `Prioritizable`, `Demolishable` (CanDemolish perk), `Storage`
  (`dropOnLoad`), `ManualDeliveryKG` for `GeneShufflerRecharge` (capacity 1). No power, no `Deconstructable`.
  `geneshuffler_kanim` has `place` and `ui` anims, so a building def can use it for preview and icon.
- Charge: `[Serialize] bool IsConsumed` (default false, so ruins start charged). A recharge landing in the storage while
  consumed is used up at once and clears `IsConsumed`; `[Serialize] RechargeRequested` un-pauses the delivery (side
  screen "Recharge").
- Use: assigning a Duplicant (Ownable; only in the `idle` state) makes a `GeneShuffle` `WorkChore<Workable>` (only when
  operational, not pre-emptable, high class) with infinite work time; `working.loop` reaches `working.complete` after
  5 s, then only `SetWorkTime(0)` (the side screen's "Complete Neural Process") completes it. `OnCompleteWork` ->
  `ApplyRandomTrait`: one trait of `DUPLICANTSTATS.GENESHUFFLERTRAITS` the Duplicant lacks (Regeneration,
  DeeperDiversLungs, SunnyDisposition, RockCrusher; no DLC gating) and an "acquired the X trait" dialog; with all four,
  a "no improving on perfection" dialog, the charge kept and the assignment cleared [seen: batch 11a].
- The errand and the work time go through `GetComponent<Workable>()`, the first Workable: on a buildable copy that is
  the `Deconstructable`, and the Duplicant "deconstructs" forever (PITFALLS #224). The `Assign` callback re-creates the
  chore whatever the state; the UI hides Assign outside `idle`, but a re-assign from code mid-use gave two traits for one
  charge [seen: batch 11a].
- A map ruin (charged, idle) with the test mod loaded: assigned, used (Regeneration given), consumed after; it still has no
  `Deconstructable` [seen: batch 13, world 8].
- Where recharges (5 kg items) come from: base game, Starmap missions (`SpaceDestination.RARE_ITEMS`, 1-2 at the
  rare-item chance); Spaced Out, `ArtifactAnalysisStationWorkable.YieldPayload` at the artifact tier's
  `payloadDropChance` (TIER_NONE 0 %, TIER0 25 % ... TIER5 100 %). Not care packages, not the Printerceptor, not world
  templates (they place pre-charged ruins only, incl. dlc4 `poi/raptor/neuralvacillator.yaml`).

## Main-thread-only facts

- `Effects.Add/Remove`, `Traits.Add/Remove`, `MinionResume.*`, `Attributes.Add/Remove(modifier)` (list mutation while workers may read during `AmountInstance.BatchUpdate`: only mutate from main-thread game code, never from a job). [inferred from AmountInstance.BatchUpdate running inside `GlobalJobManager.Run`]
- Off the main thread in vanilla: `AmountInstance.GetDelta`, `AttributeInstance.GetTotalValue`, `Attribute.ClampTotalValue`, `AmountInstance.SetValue` (inside the batch). [code: AC/Klei.AI/AmountInstance.cs RunItem]

## Changed in U60

Compared `Klei.AI/Effect`, `Effects`, `Traits`, `AttributeInstance`, `AmountInstance`, `Database/Attributes`, `Database/Amounts`, `Database/Skills`, `Database/Personalities`, `MinionResume`, `Schedule`, `ScheduleManager`, `StressMonitor`, `QualityOfLifeNeed` against `AC@744825/`.
- `Effect.AddModifierDescriptions(...)` (static) is gone; descriptors are produced by the memoizing `Effect.DescriptorMemoizer` (`CollectAllDescriptors`, `CollectModifierDescriptors`, `CollectDurationDescriptor`). `Effect.CreateTooltip` now builds with `KleiStringBuilder`. Mods calling the old helper must change. [code: AC/Klei.AI/Effect.cs]
- `AttributeInstance.GetTotalValue/GetTotalDisplayValue` now clamp through new `Attribute.ClampTotalValue` (`TotalValueLowerBound/UpperBound`); formatted strings are memoized (`MemoizedAttributeString`, `AmountInstance.MemoizedAmountString`). [code: AC/Klei.AI/AttributeInstance.cs; AC/Klei.AI/Attribute.cs]
- `Database.Attributes.AddSicknessAttribute` / `AllSicknessAttributes` added. [code: AC/Database/Attributes.cs]
- `MinionResume`: granted skills restored on load as mastered with a skill point (`GrantedSkillIDs`), `OnRestoredFromStorage` refills Breath. `AnyMinionHasPerk(perk, worldId)` / `AnyMinionHasAllPerks` now filter by `GetMyWorldId() == worldId` over all resumes; 744825 used `Components.MinionResumes.GetWorldItems(worldId, checkChildWorlds: true)`, so dupes inside rocket interiors (child worlds) are no longer counted for a planet's world id [code: AC/MinionResume.cs; code@744825: same method]. Note `AnyMinionHasAllPerks` effectively tests only the first perk (`flag |= HasPerk(...)` never resets) [code: AC/MinionResume.cs AnyMinionHasAllPerks].
- Schedules, stress and morale: no logic change found.

## Not investigated

- A modded personality in game (registration, the save-safety design in save-load-and-serialization.md): not built
  (preview renders only, kanim-data-and-loading-screen.md).
- Sicknesses/diseases (`Klei.AI.Sickness*`), `GameplayEvent`s in `Klei.AI`.
- Skills screen layout rules for modded skills (tier/group placement, hat sprites); the screen's refresh and click path is in ui-screens-and-side-screens.md.
- The content of the `modifiersFile` TextAsset.

## Sources

- Decompile U60: `AC/ModifierSet.cs`, `AC/EntityModifierSet.cs`, `AC/Db.cs`, `AC/Klei.AI/{Modifiers, ModifiersExtensions, Modifier, Attribute, AttributeInstance, Attributes, AttributeModifier, AttributeConverter, AttributeConverterInstance, AttributeLevels, Amount, AmountInstance, Effect, Effects, Trait, Traits, TraitUtil}.cs`, `AC/Database/{Attributes, Amounts, AttributeConverters, Skill, Skills, SkillGroup, SkillGroups, SkillPerk, SkillPerks, SimpleSkillPerk, SkillAttributePerk, Personalities, ScheduleBlockTypes, ScheduleGroups}.cs`, `AC/TUNING/{TRAITS, DUPLICANTSTATS, SKILLS}.cs`, `AC/MinionResume.cs`, `AC/Schedule.cs`, `AC/ScheduleManager.cs`, `AC/ScheduleBlock.cs`, `AC/ScheduleBlockType.cs`, `AC/Schedulable.cs`, `AC/StressMonitor.cs`, `AC/QualityOfLifeNeed.cs`, `AC/ChorePreconditions.cs`, `AC/ChoreConsumerState.cs`, `AC/StandardWorker.cs`.
- The test mod findings and harness batches 10-11a (2026-11-19, U60-763612): GymSchedule (`AC/ScheduleScreenEntry.cs`,
  `AC/ScheduleBlockButton.cs`, `AC/RecreationTimeMonitor.cs`), BuildableVacillator (`AC/GeneShuffler*.cs`).
- Old build: same files under `AC@744825/`.
- Reports: `FINDINGS.md` sec. 5 (AmountInstance batch on JobManager).

## Found in the Duplicant customiser's first in-game test (2026-11-23, U60) [measured]

- The twelve skill attributes pass their icon name as the constructor's **`uiFullColourSprite`** (`Database/Attributes.cs`
  101-121, 8th argument), so `Attribute.uiSprite` is null for them; `Assets.GetSprite(attr.uiFullColourSprite)` gives
  `mod_excavation` etc. (Cooking's is spelled `mod_cusine`, the sprite is `mod_cuisine`).
- Those `mod_*` sprites are 256 x 216 with the art in the middle half (sprite.bounds ~130 x 106 px): drawn into a small box
  with `preserveAspect` they read as specks. Fit `sprite.bounds` (the tight mesh) to the box instead.
- `Traits.GetTraitIds()` lists only saved traits: the model's base trait (`MinionBaseTrait`, `BionicMinionBaseTrait`) is applied
  (`HasTrait` true) but has `ShouldSave` false, so it is not in the list.
- Trait and care-package proper names carry link markup (`Skilled: <link="SWIMMING">Basic Swimming</link>`,
  `<link="FIELDRATION">Nutrient Bar</link>`): strip with `STRINGS.UI.StripLinkFormatting` for labels without rich text.
- `CharacterContainer`'s INTERESTS box (`aptitudeContainer`) has a fixed LayoutElement height (124) sized for three rows; a 4th+
  interest is laid out behind the TRAITS box, invisible. Grow its min/preferred height by one row (entry height + 4) per extra.
- `Telepad.OnAcceptDelivery` spawns a printed Duplicant at once; a care package arrives as a `CarePackage` box whose `info`
  carries id and quantity, and its contents spawn when it opens a few seconds later (game time).
