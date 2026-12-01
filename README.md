# GOAP Technique

A data-driven **Goal-Oriented Action Planning (GOAP)** system for Unity 6. NPC behaviour isn't hard-coded: it's described with ScriptableObject assets (beliefs, actions, goals, strategies) grouped into **Profiles**, and edited visually in the **GOAP Node Editor**. At runtime each agent turns its Profile into live objects and asks the planner for the cheapest sequence of actions that reaches its most important unsatisfied goal.

![NPC demo scene](Docs/Images/npc-demo.png)

- **Unity:** 6000.3.15f1 (URP)
- **Packages used:** AI Navigation (NavMesh), TextMesh Pro (via uGUI), Input System
- **Demo scene:** `Assets/Scenes/NPC_Demo.unity`

---

## Contents

1. [Quick start](#quick-start)
2. [Architecture](#architecture)
3. [How the planner works](#how-the-planner-works)
4. [Dependency Injection and the Service Locator](#dependency-injection-and-the-service-locator)
5. [The GOAP Node Editor](#the-goap-node-editor)
6. [How-to guides](#how-to-guides)
7. [The NPC profile](#the-npc-profile)
8. [The demo scene](#the-demo-scene)
9. [Editor menu reference](#editor-menu-reference)
10. [Project layout](#project-layout)
11. [Troubleshooting](#troubleshooting)

---

## Quick start

1. Open the project in Unity 6000.3.15f1.
2. Open `Assets/Scenes/NPC_Demo.unity` and press **Play**.
3. Watch the NPC work, take breaks, eat and sleep. The text over its head shows its current action and goal, and the panel at the top shows its stats and plan.
4. Open **GOAP → Open Node Editor** to see, and edit, the data that drives it.

If the scene is missing or broken, run **GOAP → Build NPC Demo Scene** to regenerate it.

---

## Architecture

The system has three layers: **data assets** that you author, the **runtime model** that each agent builds from them, and the **execution loop** that plans and runs actions.

```mermaid
flowchart LR
    subgraph Data["Data (ScriptableObjects, Assets/GOAP)"]
        P[GoapProfileDefinition<br/>'NPC']
        B[BeliefDefinition]
        A[ActionDefinition]
        G[GoalDefinition]
        S[StrategyDefinition]
        P --> B & A & G
        A -- strategy --> S
        A -- preconditions / effects --> B
        G -- desired effects --> B
    end

    subgraph Runtime["Runtime (per agent, built in Start)"]
        AB[AgentBelief]
        AA[AgentAction]
        AG[AgentGoal]
        IS[IActionStrategy]
        AA --> IS
    end

    subgraph Loop["GoapAgent.Update"]
        PL[GoapPlanner] --> AP[ActionPlan]
        AP --> AA
    end

    B -- "Build(agent)" --> AB
    S -- "Build(agent)" --> IS
    A --> AA
    G --> AG
    AG --> PL
    AA --> PL
    AB --> PL
```

### Data layer (`Assets/Scripts/GOAP/Data`)

Every piece of behaviour is an asset. The assets hold no per-agent state, so one asset can be shared by many agents and many Profiles.

| Asset | What it describes | Key fields |
|---|---|---|
| **BeliefDefinition** (abstract) | A true/false fact about the world, e.g. *AgentIsRested*. | `beliefName`, `combatOnly`, `Build(agent)` |
| ├ `ConstantBeliefDefinition` | Always the same value. A goal that wants an always-false belief can never be finished for good, so it can be chosen again and again (e.g. *Nothing* for Chill Out). | `value` |
| ├ `StatThresholdBeliefDefinition` | Compares a stat (Health, Stamina, Sleepiness) against a threshold. | `stat`, `comparison`, `threshold` |
| ├ `LocationBeliefDefinition` | "The agent is within *range* of location slot X." | `slot`, `range` |
| ├ `NavMeshPathBeliefDefinition` | Whether the NavMeshAgent currently has a path (moving/idle). | `expectedHasPath` |
| └ `SensorBeliefDefinition` | Whether a Sensor (chase/attack) sees the player. | `slot` |
| **ActionDefinition** | Something the agent can do. | `actionName`, `cost`, `strategy`, `preconditions`, `effects`, `combatOnly` |
| **GoalDefinition** | Something the agent wants to be true. | `goalName`, `priority`, `desiredEffects`, `combatOnly` |
| **StrategyDefinition** (abstract) | *How* an action is performed. | `Build(agent)` |
| ├ `MoveStrategyDefinition` | Walk to a location slot, or chase a sensor target. | `destinationKind`, `locationSlot`, `sensorSlot` |
| ├ `IdleStrategyDefinition` | Stand still for a duration (rest, eat, sleep, relax). | `duration` |
| ├ `WanderStrategyDefinition` | Walk to a random NavMesh point nearby. | `wanderRadius` |
| └ `AttackStrategyDefinition` | Play the attack animation. | — |
| **GoapProfileDefinition** | Groups one archetype's beliefs, actions and goals (e.g. *NPC*, *Enemy*, *Pet*). | `profileName`, the three lists |

> **Strategies are global.** They live in `Assets/GOAP/Strategies` and are never listed in a Profile, because the same Move/Idle/Wander strategy is usually reused across archetypes.

### Runtime layer (`Assets/Scripts/GOAP`)

| Class | Role |
|---|---|
| `GoapAgent` | The MonoBehaviour on the NPC. It owns the stats (`health`, `stamina`, `sleepiness`), the **location slots** (Home, WorkPlace, FoodShack, RestingPosition), the sensor slots, and the Profile reference. In `Start()` it builds its beliefs, actions and goals from the Profile, then runs the plan/execute loop in `Update()`. |
| `AgentBelief` | A named `Func<bool>` (plus an optional location). Built by `BeliefFactory` / `BeliefDefinition.Build`. |
| `AgentAction` | Name, cost, preconditions, effects, and one `IActionStrategy`. |
| `AgentGoal` | Name, priority, desired effects. |
| `IActionStrategy` | `CanPerform`, `Complete`, `Start`, `Update`, `Stop`. Implementations: `MoveStrategy`, `IdleStrategy`, `WanderStrategy`, `AttackStrategy` (in `Strategies.cs`). |
| `GoapPlanner` | Implements `IGoapPlanner`. Turns goals and actions into an `ActionPlan`. |
| `ActionPlan` | The chosen goal plus a `Stack<AgentAction>` (the next action is on top) and its total cost. |
| `GoapFactory` | Creates the planner. It's injected into every `GoapAgent` (see [DI](#dependency-injection-and-the-service-locator)). |
| `Sensor` | Trigger sphere that tracks a `Player`-tagged object and raises `OnTargetChanged`. |

#### Why beliefs are resolved by name

`GoapAgent` builds each belief **once** into a dictionary keyed by `BeliefName`. Actions and goals then look their beliefs up in that dictionary instead of building their own copies. The planner compares beliefs **by reference**, so a precondition and an effect only match when they are the same `AgentBelief` instance. Two belief assets with the same `beliefName` collide: the first one wins and a warning is logged.

#### Location slots

Assets can't hold references to scene objects, so they refer to places through `GoapAgent.LocationSlot` (`RestingPosition`, `FoodShack`, `WorkPlace`, `Home`). Each agent maps a slot to an actual `Transform` in the Inspector (*Known Locations*). The same `Move_ToHome` asset therefore works for every NPC, each walking to its own home.

### Execution loop (`GoapAgent.Update`)

```mermaid
flowchart TD
    U[Update] --> T[Tick stats timer, every 2 s:<br/>stamina, health, sleepiness]
    T --> Q{currentAction == null?}
    Q -- yes --> C[CalculatePlan]
    C --> H{plan has actions?}
    H -- yes --> POP[Pop next action]
    POP --> PRE{all preconditions true?}
    PRE -- yes --> START[action.Start]
    PRE -- no --> CLR[clear action + goal, replan next frame]
    H -- no --> R
    Q -- no --> R[action.Update]
    START --> R
    R --> D{action.Complete?}
    D -- yes --> STOP[action.Stop, currentAction = null<br/>stack empty → plan complete]
    D -- no --> U
    STOP --> U
```

- The agent only replans **between actions**, when `currentAction` is null.
- While a goal is in progress, `CalculatePlan` only considers goals with a **higher priority** than the current one. A more urgent goal can take over after the current step, but an equal one can't.
- A Sensor's `OnTargetChanged` (combat agents only) clears the current action and goal, forcing a fresh plan.

---

## How the planner works

`GoapPlanner` is a **regression planner with A\* search**. It works backwards from what the goal wants towards what's already true.

1. **Pick candidate goals.** Keep only goals with at least one desired effect that's currently false. Sort them by `priority`, highest first. The goal that just finished gets a −0.01 penalty, so equal-priority goals take turns instead of one repeating forever.
2. **Search each goal in turn.** A search state is the set of beliefs still required. From a state, any action whose effects include one of those beliefs can be applied: its effects are removed from the set and its preconditions are added. Beliefs that are already true are dropped.
3. **Order states by** `total cost + number of beliefs still required` (A\*). The first state with nothing left to satisfy is the cheapest plan. Each state is expanded at most once at its best cost, with a cap of 5000 expansions.
4. **Return** the first goal that can be solved, as an `ActionPlan` whose stack has the first action to perform on top.

**Costs choose between routes.** For example, with the NPC profile, when the agent is tired near work:

| Route to *AgentIsRested* | Steps | Cost |
|---|---|---|
| Break | MoveToBreakArea (1) → TakeBreak (1) | **2** ✅ |
| Home | MoveToHome (1) → Sleep (2) | 3 |

Away from work, `MoveToBreakArea` can't be used (its precondition *AgentNearWorkPlace* is false and no action produces it), so Home is the only route.

> Keep every action's `cost` **≥ 1**. The search's ordering formula assumes it. A lower cost can make the planner return a plan that isn't the cheapest.

---

## Dependency Injection and the Service Locator

The project includes two lightweight composition tools. They solve different problems.

### Dependency Injection (`Assets/DependencyInjection`)

A small reflection-based injector, adapted from [adammyhre/Unity-Dependency-Injection-Lite](https://github.com/adammyhre/Unity-Dependency-Injection-Lite).

| Piece | Meaning |
|---|---|
| `IDependencyProvider` | Marker interface for a MonoBehaviour that supplies dependencies. |
| `[Provide]` | On a method of a provider: its return value is registered under the method's return type. |
| `[Inject]` | On a field, property or method: filled from the registry. |
| `Injector` | Runs in `Awake` with `DefaultExecutionOrder(-1000)`, so before everything else. It finds every MonoBehaviour in the scene, registers all `[Provide]` methods, then fills every `[Inject]` member. A dependency that can't be resolved throws an exception naming the field and class. |

**How GOAP uses it.** `GoapFactory` is the provider, and `GoapAgent` is the consumer:

```csharp
// GoapFactory.cs: put it on any GameObject in the scene
public class GoapFactory : MonoBehaviour, IDependencyProvider
{
    [Provide] public GoapFactory ProvideFactory() => this;
    public IGoapPlanner CreatePlanner() => new GoapPlanner();
}

// GoapAgent.cs
[Inject] GoapFactory gFactory;

void Start()
{
    gPlanner = gFactory != null ? gFactory.CreatePlanner() : new GoapPlanner();
    ...
}
```

The demo scene has a **GOAP Systems** GameObject with both `Injector` and `GoapFactory`. If there's **no Injector** in the scene, the agent logs a warning and falls back to a default `GoapPlanner`, so it still works. If there **is** an Injector but no `GoapFactory`, the Injector throws `Failed to inject dependency into field 'gFactory'…` in `Awake`, because every `[Inject]` member must be resolvable. To swap in a different planner, such as a debug or a time-sliced one, change `GoapFactory.CreatePlanner()`. No agent needs to change.

**Editor helpers.** Select the `Injector` to get **Validate Dependencies**, which lists every `[Inject]` field no provider can fill, and **Clear All Injectable Fields**. `[Inject]` fields shown in the Inspector get a small icon that turns green once filled.

**Adding your own service:**

```csharp
public interface IStatsService { ... }

public class StatsService : MonoBehaviour, IDependencyProvider, IStatsService
{
    [Provide] IStatsService Provide() => this;   // registered as IStatsService
}

public class Hud : MonoBehaviour
{
    [Inject] IStatsService stats;               // the field type must match the [Provide] return type
}
```

> Injection runs once, in the Injector's `Awake`, over objects that **already exist in the scene**. Objects instantiated later aren't injected automatically. For those, use the Service Locator, or call `injector.Register(...)` and resolve manually.

### Service Locator (`Assets/Scripts/SeviceLocator`)

A scoped registry you **pull** from, rather than having values pushed in. Lookups go from the closest scope outwards:

```
ServiceLocator on a parent GameObject  →  ServiceLocator [Scene]  →  ServiceLocator [Global]
```

| Piece | Meaning |
|---|---|
| `ServiceLocator` | The container. `Register<T>(service)`, `Get<T>()`, `Get(out T)`, `TryGet(out T)`. |
| `ServiceLocator.Global` | Project-wide. Created on demand, and survives scene loads (`dontDestroyOnLoad`). |
| `ServiceLocator.ForSceneOf(mb)` | The container for that object's scene. Falls back to Global. |
| `ServiceLocator.For(mb)` | The nearest container among the object's parents, then the scene's, then Global. |
| `ServiceLocatorGlobal` / `ServiceLocatorScene` | Bootstrapper components that configure a container as Global or Scene. Add them with **GameObject → ServiceLocator → Add Global / Add Scene**. |

```csharp
// Register (e.g. in a bootstrapper's Awake)
ServiceLocator.ForSceneOf(this).Register<IStatsService>(statsService);

// Resolve (from anywhere in that scene, including objects spawned at runtime)
var stats = ServiceLocator.For(this).Get<IStatsService>();
```

**Current status:** the Service Locator is included and ready to use, but **no GOAP code depends on it yet**. Only DI is wired up, for `GoapFactory`.

### Which one to use

| Use **DI** (`[Inject]`) when… | Use the **Service Locator** when… |
|---|---|
| The object is placed in the scene at edit time. | The object is spawned at runtime (pooled enemies, projectiles). |
| You want dependencies visible as fields, checked with *Validate Dependencies*. | You need per-scene or per-hierarchy scoping, or a service that survives scene loads. |
| e.g. `GoapAgent` getting its `GoapFactory`. | e.g. a global audio or save service, or a spawned agent finding the scene's planner factory. |

---

## The GOAP Node Editor

**GOAP → Open Node Editor**

![GOAP Node Editor](Docs/Images/node-editor.png)

The graph is a **live view of the assets**, not a separate copy. Drawing or deleting a wire edits the underlying asset's `preconditions`, `effects`, `desiredEffects` or `strategy` immediately, exactly as editing the lists in the Inspector would.

| Colour | Node | Ports |
|---|---|---|
| 🟪 Purple | Belief | in (set by an action's effect) / out (used as a precondition or a goal's desired effect) |
| 🟦 Blue | Action | **Preconditions** in, **Strategy** in, **Effects** out |
| 🟩 Green | Goal | **Desired Effects** in |
| 🟧 Amber | Strategy | **Strategy** out |
| 🟥 Red border | Combat-only (only used when the agent's *Can Fight* is on) | |

Only meaningful connections are allowed: Belief → Action precondition, Belief → Goal, Action effect → Belief, Strategy → Action.

- **Profiles panel (left):** one tab per Profile. A tab filters the Beliefs, Actions and Goals down to that Profile's lists. Strategies always show, since they're global. **+ New Profile** creates one.
- **Inspector panel (right):** select a node to edit its asset's fields in place.
- **Right-click the canvas** to create nodes, auto-arrange, or refresh:

  ![Context menu](Docs/Images/node-editor-context-menu.png)

- **Auto Arrange** (toolbar or right-click) lays the graph out as left-to-right chains: strategies and precondition beliefs → actions → effect beliefs → goals. Nodes with no connections go in a column on the far left. Positions are saved to `Assets/GOAP/GraphLayout.asset`, and you can still drag nodes afterwards.
- **Deleting a node deletes the asset** (with a confirmation). To take an asset out of a Profile *without* deleting it, right-click the node → **Remove from '<Profile>'**.
- **Node titles show the display name** (`actionName`, `goalName`, `beliefName`), which can differ from the asset's file name. For example, the action shown as *MoveToBreakArea* is stored as `MoveFromWorkPlaceToRestArea.asset`, which is how the Inspector lists it.

---

## How-to guides

### Create a new Profile (archetype)

1. Node Editor → **+ New Profile** → choose a name and location (default `Assets/GOAP/Profiles`).
2. With its tab selected, create Beliefs, Actions and Goals from the right-click menu. Each new one is **automatically added to the active Profile** and saved under `Assets/GOAP/Profiles/<Profile>/Beliefs|Actions|Goals`.
3. To reuse an existing asset in another Profile, add it to that Profile's list in the Inspector. A Profile's lists record which assets it uses; they don't own them.
4. Assign the Profile to the agent's **GoapAgent → GOAP Profile** field.

![Profile in the Inspector](Docs/Images/profile-inspector.png)

> A belief, action or goal must be **in the agent's Profile** to exist at runtime. An action whose precondition belief isn't in the Profile logs a warning and the precondition is ignored. The Node Editor tab shows exactly what the Profile contains.

### Create a Belief

Right-click → **Create Belief → Constant / Stat Threshold / NavMesh Path / Location / Sensor**, then set its fields in the right-hand panel:

| Type | Example | Settings |
|---|---|---|
| Stat Threshold | *AgentIsRested* | Stamina, GreaterOrEqual, 50 |
| Location | *AgentAtHome* | slot Home, range 1.5 |
| Location (wider) | *AgentNearWorkPlace* | slot WorkPlace, range 10 |
| Constant | *Nothing* | value false (a goal that wants it can be chosen again and again) |
| NavMesh Path | *AgentMoving* | expectedHasPath true |

Give it a unique **Belief Name**. That's the key actions and goals match on.

### Create a Strategy

Right-click → **Create Strategy → Idle / Wander / Move / Attack** (saved to `Assets/GOAP/Strategies`).

- **Move:** *Fixed Location* + a slot (walks there and completes within 0.5 m), or *Sensor Target* + a sensor slot (chases and stops 2 m short).
- **Idle:** `duration` in seconds. Stats regenerate while idling on the right spot.
- **Wander:** `wanderRadius`.

### Create an Action

1. Right-click → **Create Action**. Set **Action Name** and **Cost**.
2. Wire a **Strategy** into its *Strategy* port. An action without a strategy is skipped at runtime, with a warning.
3. Wire beliefs that must be true **before** it runs into *Preconditions*.
4. Wire its *Effects* to the beliefs it makes true.

The NPC's Sleep action is built like this:

```
Idle_Sleep (Idle, 8 s) ──► Sleep (cost 2) ──► AgentIsRested
AgentAtHome ───────────►   precondition   └─► AgentWellSlept
```

### Create a Goal

1. Right-click → **Create Goal**. Set **Goal Name** and **Priority** (higher wins).
2. Wire the beliefs that should be true when the goal is done into *Desired Effects*.

Priorities used by the NPC: idle goals **1**, needs **2**, sleep **2.5**, combat **3**.

### Build a plan, i.e. a behaviour chain

Plans aren't authored directly. The planner builds them from **chains of preconditions and effects**, so to create a behaviour you make sure a path exists from the current world state to the goal:

```
Goal  ◄── desired effect ── Belief B ◄── effect ── Action 2 ◄── precondition ── Belief A ◄── effect ── Action 1
```

Checklist when a goal is never chosen:
- Every belief in the chain is **in the Profile**.
- The first action in the chain has preconditions that can be true now, or no preconditions.
- No higher-priority goal is always unsatisfied and keeps winning.
- Use **Auto Arrange**: a chain that doesn't reach its goal on the right-hand side has a gap.

To choose **between** routes, adjust costs (see [How the planner works](#how-the-planner-works)), or gate a route with a precondition only true in the right situation, as *AgentNearWorkPlace* does for breaks.

### Add a new location

1. `GoapAgent.cs`: add a value to `LocationSlot`, a `[SerializeField] Transform` field, and a case in `ResolveLocation`. **Append** new enum values at the end, because assets store the number.
2. Create a Location belief and a Move strategy for the new slot.
3. Assign the Transform on each agent (*Known Locations*).

### Add a new stat

Follow `sleepiness` as the example: add a public field on `GoapAgent`, change it in `UpdateStats()`, add a `GoapStat` value and a case in `StatThresholdBeliefDefinition.Build`, then create Stat Threshold beliefs for it.

### Add a new belief or strategy type (code)

1. Subclass `BeliefDefinition` (implement `Build(agent)`, usually via `BeliefFactory.Build(BeliefName, () => …)`), or subclass `StrategyDefinition` and return a new `IActionStrategy`.
2. Add a `[CreateAssetMenu]` attribute, and a menu entry in `GoapGraphView.OnBuildContextualMenu` so it appears under right-click → *Create Belief/Strategy*.

---

## The NPC profile

The *NPC* profile models a worker's day:

```mermaid
flowchart LR
    W[Work<br/>prio 2] --- MW[MoveToWorkPlace]
    KS[KeepStaminaUp<br/>prio 2] --- BR[near work:<br/>MoveToBreakArea → TakeBreak]
    KS --- SL[elsewhere:<br/>MoveToHome → Sleep]
    GS[GetSomeSleep<br/>prio 2.5] --- SL2[MoveToHome → Sleep]
    KH[KeepHealthUp<br/>prio 2] --- EA[MoveToEatingPosition → Eat]
    CO[Chill Out / Wander<br/>prio 1] --- RW[Relax / Wander Around]
```

| Stat | Changes every 2 s | Restored by |
|---|---|---|
| Health | −3 | +20 while at the Food Shack (*Eat*, 5 s) |
| Stamina | −4.5 | +20 while at the Break Area (*TakeBreak*, 5 s) or Home (*Sleep*, 8 s) |
| Sleepiness | +2.5 | −25 while at Home (*Sleep*) |

- Stats only regenerate while the agent is **standing on the spot** (within 1.5 m), not when walking past. The *AgentAt…* beliefs for Home, Food Shack and Break Area use the same 1.5 m range, so the planner never thinks the agent has arrived before its stats start regenerating.
- Breaks restore stamina but **not** sleepiness. The NPC can take a break or two at work, but once sleepiness reaches 75 (*AgentWellSlept* becomes false) it goes home to sleep.
- Combat actions and goals (*ChasePlayer*, *AttackPlayer*, *SeekAndDestroy*) are **combat only**. They're ignored unless the agent's *Can Fight* box is ticked and its Sensors are assigned.

---

## The demo scene

`Assets/Scenes/NPC_Demo.unity` is generated by **GOAP → Build NPC Demo Scene** (`Assets/Scripts/Demo/Editor/NpcDemoSceneBuilder.cs`). Re-running it rebuilds the scene from scratch, so make permanent changes in the builder, not in the scene.

| Object | What it is |
|---|---|
| **GOAP Systems** | `Injector` + `GoapFactory` |
| **Environment** | Ground plane and buildings, with a `NavMeshSurface` (baked to `Assets/Scenes/NPC_Demo/NavMesh.asset`) |
| **Locations** | One child per location: the disc marker is the Transform the agent walks to, plus a camera-facing sign |
| **NPC** | Instance of `Assets/Prefabs/Agent.prefab`, with its location slots assigned and a **Status Label** (`NpcStatusLabel`) above its head |
| **Main Camera** | `TopDownFollowCamera`: fixed 65° pitch, smooth follow |
| **HUD** | Top-centre panel (`NpcStatsHud`): Health, Stamina and Sleepiness bars, goal, action, and the rest of the plan |

Runtime helpers live in `Assets/Scripts/Demo`: `FaceCamera` (rotates world text to match the camera), `NpcStatusLabel`, `TopDownFollowCamera`, `NpcStatsHud`.

---

## Editor menu reference

| Menu | Does |
|---|---|
| **GOAP → Open Node Editor** | The graph editor described above. |
| **GOAP → Build NPC Demo Scene** | (Re)builds `NPC_Demo.unity`, including the NavMesh bake. |
| **GOAP → Generate Default Agent Data** | (Re)creates the *NPC* profile's default assets, matching the current design (Work, Break Area, Sleep, Sleepiness), and merges them into the profile, **keeping** anything else already there. It **resets the fields of the assets it defines** to the values in `GoapDataBootstrapper.cs`, so if you tune one of those assets by hand, update the generator too, or re-running it will undo your change. |
| **GOAP → Migrate Selected Agent To Profile…** | Moves an agent's old per-agent lists into a Profile asset. |
| **GOAP → Migrate Door Names to WorkPlace-Home (One-Time)** | Renames old *DoorOne/DoorTwo* assets. Already applied. |
| **GameObject → ServiceLocator → Add Global / Add Scene** | Adds a Service Locator container. |

---

## Project layout

```
Assets/
├─ DependencyInjection/          Injector, [Inject]/[Provide], editor drawer + icon
├─ GOAP/                         ← authored data (assets)
│  ├─ Beliefs/  Actions/  Goals/  Strategies/
│  ├─ Profiles/NPC.asset         + Profiles/NPC/Goals/ (Work, GetSomeSleep)
│  └─ GraphLayout.asset          node positions for the Node Editor
├─ Scripts/
│  ├─ GOAP/                      runtime: GoapAgent, GoapPlanner, AgentAction/Goal/Belief, Strategies, Sensor
│  │  ├─ Data/                   ScriptableObject definitions
│  │  └─ Editor/                 Node Editor, auto-layout, inspectors, generators/migrations
│  ├─ Demo/                      HUD, status label, camera, billboard (+ Editor/ scene builder)
│  ├─ SeviceLocator/             Service Locator
│  ├─ Animation/                 AnimationController (Speed/Locomotion/Attack)
│  └─ Utilities/                 CountdownTimer, Vector3/GameObject extensions
├─ Prefabs/Agent.prefab          the NPC
└─ Scenes/NPC_Demo.unity         demo scene
Docs/Images/                     README screenshots
```

---

## Troubleshooting

| Symptom | Likely cause |
|---|---|
| `gFactory was not injected` warning | No `Injector` or `GoapFactory` in the scene. The agent still works with a default planner. |
| `[GoapAgent] Agent: homePosition is not assigned` on load | Logged for the **prefab asset**, which has no scene references. The scene instance has them; harmless. |
| `No plan found for: X` | Goal X wants something no chain of actions in the Profile can produce. Check that every link is in the Profile. |
| A goal is never pursued | It isn't in the agent's Profile (check the Profile tab), or a higher-priority goal always wins. |
| The NPC "arrives" and leaves at once | There's no action to perform at that location. Arriving only satisfies a belief. Add an Idle action there, as Sleep and TakeBreak do. |
| A stat doesn't regenerate during an idle action | The idle action started without the agent being within 1.5 m of the spot. Keep that location belief's range at 1.5 m. |
| A Profile's custom goals disappeared | Older versions of *Generate Default Agent Data* replaced the Profile's lists. It now merges them; re-add anything that was lost. |
| A hand-tuned value reverted | *Generate Default Agent Data* was run, and it writes the values in `GoapDataBootstrapper.cs`. Put your value in the generator as well. |
