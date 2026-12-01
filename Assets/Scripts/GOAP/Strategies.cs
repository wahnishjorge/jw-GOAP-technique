using Animation;
using System;
using UnityEngine;
using UnityEngine.AI;

namespace GoapSystem
{
    // TODO Migrate Strategies, Beliefs, Actions and Goals to Scriptable Objects and create Node Editor for them
    public interface IActionStrategy
    {
        bool CanPerform { get; }
        bool Complete { get; }

        void Start()
        {
            // noop
        }

        void Update(float deltaTime)
        {
            // noop
        }

        void Stop()
        {
            // noop
        }
    }

    public class AttackStrategy : IActionStrategy
    {
        public bool CanPerform => true; // Agent can always attack
        public bool Complete { get; private set; }

        readonly CountdownTimer timer;
        readonly AnimationController animations;

        public AttackStrategy(AnimationController animations)
        {
            this.animations = animations;
            timer = new CountdownTimer(animations.GetAnimationLength(animations.attackClip));
            timer.OnTimerStart += () => Complete = false;
            timer.OnTimerStop += () => Complete = true;
        }

        public void Start()
        {
            timer.Start();
            animations.Attack();
        }

        public void Update(float deltaTime) => timer.Tick(deltaTime);
    }

    public class MoveStrategy : IActionStrategy
    {
        // How close counts as "arrived". Must stay well inside the location beliefs' range (3m),
        // and small enough that the agent visibly reaches the spot before its next action starts.
        public const float DefaultArriveDistance = 0.5f;

        readonly NavMeshAgent agent;
        readonly Func<Vector3> destination;
        readonly float arriveDistance;

        public bool CanPerform => !Complete;

        // remainingDistance is only meaningful once a path exists; before that (or if the
        // destination couldn't be reached at all) it reads 0, which used to complete the move on
        // the spot. A missing path after the request has resolved still completes, so an
        // unreachable target can't leave the agent stuck on this action forever.
        public bool Complete => !agent.pathPending &&
            (!agent.hasPath || agent.remainingDistance <= Mathf.Max(arriveDistance, agent.stoppingDistance));

        public MoveStrategy(NavMeshAgent agent, Func<Vector3> destination, float arriveDistance = DefaultArriveDistance)
        {
            this.agent = agent;
            this.destination = destination;
            this.arriveDistance = arriveDistance;
        }

        public void Start() => agent.SetDestination(destination());
        public void Stop() => agent.ResetPath();
    }

    public class WanderStrategy : IActionStrategy
    {
        readonly NavMeshAgent agent;
        readonly float wanderRadius;

        public bool CanPerform => !Complete;
        public bool Complete => agent.remainingDistance <= 2f && !agent.pathPending;

        public WanderStrategy(NavMeshAgent agent, float wanderRadius)
        {
            this.agent = agent;
            this.wanderRadius = wanderRadius;
        }

        public void Start()
        {
            for (int i = 0; i < 5; i++)
            {
                Vector3 randomDirection = (UnityEngine.Random.insideUnitSphere * wanderRadius).With(y: 0);
                NavMeshHit hit;

                // Skip points closer than the completion distance, which would end the wander
                // on the spot without the agent moving at all.
                if (NavMesh.SamplePosition(agent.transform.position + randomDirection, out hit, wanderRadius, 1) &&
                    Vector3.Distance(hit.position, agent.transform.position) > 3f)
                {
                    agent.SetDestination(hit.position);
                    return;
                }
            }
        }
    }

    public class IdleStrategy : IActionStrategy
    {
        public bool CanPerform => true; // Agent can always Idle
        public bool Complete { get; private set; }

        readonly CountdownTimer timer;

        public IdleStrategy(float duration)
        {
            timer = new CountdownTimer(duration);
            timer.OnTimerStart += () => Complete = false;
            timer.OnTimerStop += () => Complete = true;
        }

        public void Start() => timer.Start();
        public void Update(float deltaTime) => timer.Tick(deltaTime);
    }
}
