using Animation;
using DependencyInjection;
using GoapSystem.Data;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

namespace GoapSystem
{

    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(AnimationController))]
    [RequireComponent(typeof(Rigidbody))]
    public class GoapAgent : MonoBehaviour
    {
        // Named "slots" this agent exposes to the Data ScriptableObjects (LocationBeliefDefinition,
        // MoveStrategyDefinition, SensorBeliefDefinition, ...) so an asset can say "the food shack
        // location" without needing its own reference into a specific agent instance's Transforms.
        public enum LocationSlot { RestingPosition, FoodShack, WorkPlace, Home }
        public enum SensorSlot { Chase, Attack }

        [Header("Combat")]
        [Tooltip("Non-combat NPCs (e.g. workers) should leave this off: it strips the chase/attack actions, " +
            "the SeekAndDestroy goal, and the sensor-based beliefs entirely, instead of leaving them in but non-functional.")]
        [SerializeField] bool canFight;

        [Header("Sensors")]
        [Tooltip("Only required when Can Fight is enabled.")]
        [SerializeField] Sensor chaseSensor;
        [Tooltip("Only required when Can Fight is enabled.")]
        [SerializeField] Sensor attackSensor;

        [Header("Known Locations")]
        [SerializeField] Transform restingPosition;
        [SerializeField] Transform foodShack;
        [FormerlySerializedAs("doorOnePosition")]
        [SerializeField] Transform workPlacePosition;
        [FormerlySerializedAs("doorTwoPosition")]
        [SerializeField] Transform homePosition;

        [Header("GOAP Profile")]
        [Tooltip("The Belief/Action/Goal 'Holder' for this agent (e.g. an NPC/Enemy/Pet profile). " +
            "If assigned, this is used instead of the legacy per-agent lists below. Create/reuse one " +
            "via the GOAP node editor's profile tabs, or migrate this agent's existing legacy lists " +
            "into a new Profile via GOAP > Migrate Selected Agent To Profile...")]
        [SerializeField] GoapProfileDefinition profile;

        [Header("GOAP Data (Legacy)")]
        [Tooltip("Only used when no Profile above is assigned. Prefer moving this into a Profile " +
            "asset (GOAP > Migrate Selected Agent To Profile...) so it can be shared/reused and " +
            "edited from the node editor's profile tabs.")]
        [HideInInspector]
        [SerializeField] List<BeliefDefinition> beliefDefinitions = new();
        [HideInInspector]
        [SerializeField] List<ActionDefinition> actionDefinitions = new();
        [HideInInspector]
        [SerializeField] List<GoalDefinition> goalDefinitions = new();

        // Whichever source is actually driving this agent right now: the Profile if one is
        // assigned, otherwise the legacy per-agent lists (kept only for agents not yet migrated).
        IReadOnlyList<BeliefDefinition> ActiveBeliefDefinitions => profile != null ? profile.BeliefDefinitions : beliefDefinitions;
        IReadOnlyList<ActionDefinition> ActiveActionDefinitions => profile != null ? profile.ActionDefinitions : actionDefinitions;
        IReadOnlyList<GoalDefinition> ActiveGoalDefinitions => profile != null ? profile.GoalDefinitions : goalDefinitions;

        NavMeshAgent navMeshAgent;
        AnimationController animations;
        Rigidbody rb;

        public NavMeshAgent NavMeshAgent => navMeshAgent;
        public AnimationController Animations => animations;

        [Header("Stats")]
        public float health = 100;
        public float stamina = 100;
        [Tooltip("Builds up while awake; only sleeping at Home brings it back down. Breaks at the " +
            "Rest/Break Area restore stamina but not this, so eventually the agent has to go home.")]
        public float sleepiness = 0;

        // How close the agent must be to a rest/food/home spot for its stats to regenerate. Moves
        // arrive within 0.5m, so this only counts actually being there (resting, eating, sleeping),
        // not walking past on the way somewhere else. Keep the AgentAtRestingPosition/AgentAtHome/
        // AgentAtFoodShack belief assets' range at this same value, or the planner can think the
        // agent is "there" (and skip the walk) while its stats still aren't regenerating.
        const float StatRegenRange = 1.5f;

        CountdownTimer statsTimer;

        GameObject target;
        Vector3 destination;

        AgentGoal lastGoal;
        public AgentGoal currentGoal;
        public ActionPlan actionPlan;
        public AgentAction currentAction;

        public Dictionary<string, AgentBelief> beliefs;
        public HashSet<AgentAction> actions;
        public HashSet<AgentGoal> goals;

        [Inject] GoapFactory gFactory;
        IGoapPlanner gPlanner;

        void Awake()
        {
            navMeshAgent = GetComponent<NavMeshAgent>();
            animations = GetComponent<AnimationController>();
            rb = GetComponent<Rigidbody>();
            rb.freezeRotation = true;
        }

        void Start()
        {
            if (gFactory == null)
            {
                Debug.LogWarning($"[GoapAgent] {gameObject.name}: gFactory was not injected (no Injector in the scene, or GoapFactory isn't registered as a provider). Falling back to a default GoapPlanner.", this);
            }

            gPlanner = gFactory != null ? gFactory.CreatePlanner() : new GoapPlanner();

            SetupTimers();
            SetupBeliefs();
            SetupActions();
            SetupGoals();
        }

        // Resolves a named location slot to this agent's actual Transform. Used by
        // LocationBeliefDefinition and (via ResolveDestination) MoveStrategyDefinition.
        public Transform ResolveLocation(LocationSlot slot) => slot switch
        {
            LocationSlot.RestingPosition => restingPosition,
            LocationSlot.FoodShack => foodShack,
            LocationSlot.WorkPlace => workPlacePosition,
            LocationSlot.Home => homePosition,
            _ => null,
        };

        // Resolves a named sensor slot to this agent's actual Sensor. Used by
        // SensorBeliefDefinition and MoveStrategyDefinition's SensorTarget destination kind.
        public Sensor ResolveSensor(SensorSlot slot) => slot switch
        {
            SensorSlot.Chase => chaseSensor,
            SensorSlot.Attack => attackSensor,
            _ => null,
        };

        // Falls back to the agent's own position (a no-op destination) and logs a warning instead
        // of throwing when a known-location Transform hasn't been assigned in the Inspector.
        public Vector3 ResolveDestination(LocationSlot slot)
        {
            Transform location = ResolveLocation(slot);
            if (location != null) return location.position;

            Debug.LogWarning($"[GoapAgent] {gameObject.name}: {slot} is not assigned; using current position instead.", this);
            return transform.position;
        }

        void SetupBeliefs()
        {
            beliefs = new Dictionary<string, AgentBelief>();

            foreach (var def in ActiveBeliefDefinitions)
            {
                if (def == null)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: beliefDefinitions has an empty (missing) entry; skipping.", this);
                    continue;
                }
                if (def.CombatOnly && !canFight) continue;

                if (beliefs.ContainsKey(def.BeliefName))
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: duplicate belief name '{def.BeliefName}' (from '{def.name}'); keeping the first one registered.", this);
                    continue;
                }

                beliefs[def.BeliefName] = def.Build(this);
            }
        }

        void SetupActions()
        {
            actions = new HashSet<AgentAction>();

            foreach (var def in ActiveActionDefinitions)
            {
                if (def == null)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: actionDefinitions has an empty (missing) entry; skipping.", this);
                    continue;
                }
                if (def.CombatOnly && !canFight) continue;

                var action = BuildAction(def);
                if (action != null) actions.Add(action);
            }
        }

        AgentAction BuildAction(ActionDefinition def)
        {
            if (def.Strategy == null)
            {
                Debug.LogWarning($"[GoapAgent] {gameObject.name}: action '{def.ActionName}' ({def.name}) has no Strategy assigned; skipping it entirely.", this);
                return null;
            }

            var builder = new AgentAction.Builder(def.ActionName)
                .WithCost(def.Cost)
                .WithStrategy(def.Strategy.Build(this));

            foreach (var belief in ResolveBeliefs(def.Preconditions, def, "precondition"))
            {
                builder.AddPrecondition(belief);
            }
            foreach (var belief in ResolveBeliefs(def.Effects, def, "effect"))
            {
                builder.AddEffect(belief);
            }

            return builder.Build();
        }

        void SetupGoals()
        {
            goals = new HashSet<AgentGoal>();

            foreach (var def in ActiveGoalDefinitions)
            {
                if (def == null)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: goalDefinitions has an empty (missing) entry; skipping.", this);
                    continue;
                }
                if (def.CombatOnly && !canFight) continue;

                var builder = new AgentGoal.Builder(def.GoalName).WithPriority(def.Priority);

                foreach (var belief in ResolveBeliefs(def.DesiredEffects, def, "desired effect"))
                {
                    builder.WithDesiredEffect(belief);
                }

                goals.Add(builder.Build());
            }
        }

        // Looks a BeliefDefinition reference (from an ActionDefinition/GoalDefinition) up in the
        // beliefs dictionary already built by SetupBeliefs(). Deliberately does NOT call
        // BeliefDefinition.Build() again here: the planner relies on preconditions/effects/desired
        // effects sharing the exact same AgentBelief instance as the one in `beliefs`, since
        // AgentBelief has no value equality and GoapPlanner compares them by reference.
        IEnumerable<AgentBelief> ResolveBeliefs(IEnumerable<BeliefDefinition> defs, ScriptableObject owner, string role)
        {
            foreach (var beliefDef in defs)
            {
                if (beliefDef == null)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: '{owner.name}' has an empty {role} reference; skipping.", this);
                    continue;
                }

                if (beliefs.TryGetValue(beliefDef.BeliefName, out var belief))
                {
                    yield return belief;
                }
                else
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: '{owner.name}'s {role} '{beliefDef.BeliefName}' isn't registered on this agent (missing from beliefDefinitions, or skipped as combat-only); the {role} will be ignored.", this);
                }
            }
        }

        void SetupTimers()
        {
            statsTimer = new CountdownTimer(2f);
            statsTimer.OnTimerStop += () =>
            {
                UpdateStats();
                statsTimer.Start();
            };
            statsTimer.Start();
        }

        // TODO move to stats system
        void UpdateStats()
        {
            bool atHome = IsAtHome();

            // Stamina comes back while on a break at the Rest Area or sleeping at Home.
            stamina += IsAtRestingPosition() || atHome ? 20 : -4.5f;
            health += IsAtFoodShack() ? 20 : -3;
            sleepiness += atHome ? -25 : 2.5f;
            stamina = Mathf.Clamp(stamina, 0, 100);
            health = Mathf.Clamp(health, 0, 100);
            sleepiness = Mathf.Clamp(sleepiness, 0, 100);
        }

        bool IsAtRestingPosition()
        {
            if (restingPosition == null)
            {
                Debug.LogWarning($"[GoapAgent] {gameObject.name}: restingPosition is not assigned; stamina regen check skipped.", this);
                return false;
            }
            return transform.position.IsWithinRangeOf(restingPosition.position, StatRegenRange);
        }

        // No warning when unassigned: Home is optional for stamina (the Rest Area still works).
        bool IsAtHome() =>
            homePosition != null && transform.position.IsWithinRangeOf(homePosition.position, StatRegenRange);

        bool IsAtFoodShack()
        {
            if (foodShack == null)
            {
                Debug.LogWarning($"[GoapAgent] {gameObject.name}: foodShack is not assigned; health regen check skipped.", this);
                return false;
            }
            return transform.position.IsWithinRangeOf(foodShack.position, StatRegenRange);
        }

        void OnEnable()
        {
            if (!canFight) return;

            if (chaseSensor != null)
            {
                chaseSensor.OnTargetChanged += HandleTargetChanged;
            }
            else
            {
                Debug.LogWarning($"[GoapAgent] {gameObject.name}: canFight is enabled but chaseSensor is not assigned; target-change events will not be handled.", this);
            }
        }
        void OnDisable()
        {
            if (!canFight) return;

            if (chaseSensor != null)
            {
                chaseSensor.OnTargetChanged -= HandleTargetChanged;
            }
        }

        void OnValidate()
        {
            if (canFight)
            {
                if (chaseSensor == null)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: canFight is enabled but chaseSensor is not assigned.", this);
                }
                if (attackSensor == null)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: canFight is enabled but attackSensor is not assigned.", this);
                }
            }

            if (profile == null)
            {
                bool hasLegacyData = beliefDefinitions.Count > 0 || actionDefinitions.Count > 0 || goalDefinitions.Count > 0;
                Debug.LogWarning(hasLegacyData
                    ? $"[GoapAgent] {gameObject.name}: no Profile is assigned; falling back to this agent's legacy belief/action/goal lists. Run GOAP > Migrate Selected Agent To Profile... to move them into a reusable Profile asset."
                    : $"[GoapAgent] {gameObject.name}: no Profile is assigned and the legacy lists are empty; this agent won't have any beliefs/actions/goals to plan with.", this);
            }
            else
            {
                if (profile.BeliefDefinitions.Count == 0)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: Profile '{profile.ProfileName}' has no belief definitions; this agent won't have any beliefs to plan with.", this);
                }
                if (profile.ActionDefinitions.Count == 0)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: Profile '{profile.ProfileName}' has no action definitions; this agent won't have any actions to plan with.", this);
                }
                if (profile.GoalDefinitions.Count == 0)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: Profile '{profile.ProfileName}' has no goal definitions; this agent won't have any goals to pursue.", this);
                }
            }

            WarnAboutMissingEntries(ActiveBeliefDefinitions, "beliefDefinitions");
            WarnAboutMissingEntries(ActiveActionDefinitions, "actionDefinitions");
            WarnAboutMissingEntries(ActiveGoalDefinitions, "goalDefinitions");
        }

        void WarnAboutMissingEntries<T>(IReadOnlyList<T> list, string listName) where T : Object
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == null)
                {
                    Debug.LogWarning($"[GoapAgent] {gameObject.name}: {listName}[{i}] is empty (missing).", this);
                }
            }
        }

        void HandleTargetChanged()
        {
            Debug.Log("Target changed, clearing current action and goal");
            // Force the planner to re-evaluate the plan
            currentAction = null;
            currentGoal = null;
        }

        void Update()
        {
            statsTimer.Tick(Time.deltaTime);
            animations.SetSpeed(navMeshAgent.velocity.magnitude);

            // Update the plan and current action if there is one
            if (currentAction == null)
            {
                Debug.Log("Calculating any potential new plan");
                CalculatePlan();

                if (actionPlan != null && actionPlan.Actions.Count > 0)
                {
                    navMeshAgent.ResetPath();

                    currentGoal = actionPlan.AgentGoal;
                    Debug.Log($"Goal: {currentGoal.Name} with {actionPlan.Actions.Count} actions in plan");
                    currentAction = actionPlan.Actions.Pop();
                    Debug.Log($"Popped action: {currentAction.Name}");
                    // Verify all precondition effects are true
                    if (currentAction.Preconditions.All(b => b.Evaluate()))
                    {
                        currentAction.Start();
                    }
                    else
                    {
                        Debug.Log("Preconditions not met, clearing current action and goal");
                        currentAction = null;
                        currentGoal = null;
                    }
                }
            }

            // If we have a current action, execute it
            if (actionPlan != null && currentAction != null)
            {
                currentAction.Update(Time.deltaTime);

                if (currentAction.Complete)
                {
                    Debug.Log($"{currentAction.Name} complete");
                    currentAction.Stop();
                    currentAction = null;

                    if (actionPlan.Actions.Count == 0)
                    {
                        Debug.Log("Plan complete");
                        lastGoal = currentGoal;
                        currentGoal = null;
                    }
                }
            }
        }

        void CalculatePlan()
        {
            var priorityLevel = currentGoal?.Priority ?? 0;

            HashSet<AgentGoal> goalsToCheck = goals;

            // If we have a current goal, we only want to check goals with higher priority
            if (currentGoal != null)
            {
                Debug.Log("Current goal exists, checking goals with higher priority");
                goalsToCheck = new HashSet<AgentGoal>(goals.Where(g => g.Priority > priorityLevel));
            }

            var potentialPlan = gPlanner.Plan(this, goalsToCheck, lastGoal);
            if (potentialPlan != null)
            {
                actionPlan = potentialPlan;
            }
        }
    }
}
