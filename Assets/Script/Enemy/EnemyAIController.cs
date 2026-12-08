using System.Collections;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class EnemyAIController : MonoBehaviour
{
    private enum State
    {
        Patrol, // 自由巡回（ランダム徘徊）
        Chase,  // 追跡
        Attack  // 攻撃
    }

    [Header("自由巡回設定")]
    [SerializeField] private float patrolSpeed = 2.5f;
    [SerializeField] private float wanderRadius = 20f;
    [SerializeField] private float minWanderDistance = 5f;
    [SerializeField] private float waitTimeAtPoint = 1.5f;
    [SerializeField] private float waypointReachDistance = 1.0f;
    [SerializeField] private float stuckTimeout = 5.0f;

    [Header("視界・索敵設定")]
    [SerializeField] private string targetTag = "Player";
    [SerializeField] private float viewDistance = 12f;
    [SerializeField, Range(0f, 180f)] private float viewAngle = 110f;
    [SerializeField] private float proximityDetectRadius = 2.8f; // 目線関係なく気づく周囲の距離（360度）
    [SerializeField] private float eyeHeight = 1.4f;
    [SerializeField] private LayerMask obstacleMask = ~0;
    [SerializeField] private float loseTargetTime = 4.0f;

    [Header("追跡・攻撃設定")]
    [SerializeField] private float chaseSpeed = 5.0f;
    [SerializeField] private float attackRange = 2.0f;
    [SerializeField] private float attackCooldown = 1.5f;
    [SerializeField] private float attackWindup = 0.35f;
    [SerializeField] private int attackDamage = 10;

    private NavMeshAgent agent;
    private Animator animator;
    private State currentState = State.Patrol;

    private float waitTimer = 0f;
    private float stuckTimer = 0f;
    private float loseTargetTimer = 0f;
    private float lastAttackTime = -999f;
    private bool isAttacking = false;
    private bool hasWanderDestination = false;

    private Transform targetPlayer;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
    }

    private void Start()
    {
        EnterPatrolState();
    }

    private void Update()
    {
        if (animator != null && agent != null)
        {
            animator.SetFloat("speed", agent.velocity.magnitude);
        }

        if (isAttacking) return;

        bool canDetectPlayer = CheckCanDetectPlayer();

        if (canDetectPlayer && targetPlayer != null)
        {
            loseTargetTimer = 0f;

            float distanceToPlayer = Vector3.Distance(transform.position, targetPlayer.position);
            if (distanceToPlayer <= attackRange)
            {
                currentState = State.Attack;
            }
            else
            {
                currentState = State.Chase;
            }
        }
        else if (currentState == State.Chase || currentState == State.Attack)
        {
            loseTargetTimer += Time.deltaTime;
            if (loseTargetTimer >= loseTargetTime)
            {
                targetPlayer = null;
                EnterPatrolState();
            }
            else
            {
                currentState = State.Chase;
            }
        }

        switch (currentState)
        {
            case State.Patrol:
                UpdatePatrol();
                break;
            case State.Chase:
                UpdateChase();
                break;
            case State.Attack:
                UpdateAttack();
                break;
        }
    }

    public void SetPatrolPointsIfEmpty(Transform[] points)
    {
        // 自由巡回モードのため固定ポイントは使用しない
    }

    private void EnterPatrolState()
    {
        currentState = State.Patrol;
        agent.isStopped = false;
        agent.speed = patrolSpeed;
        waitTimer = 0f;
        stuckTimer = 0f;
        hasWanderDestination = false;

        PickNewWanderDestination();
    }

    private void UpdatePatrol()
    {
        if (agent == null || !agent.isOnNavMesh) return;

        agent.isStopped = false;
        agent.speed = patrolSpeed;

        if (!hasWanderDestination)
        {
            PickNewWanderDestination();
            return;
        }

        stuckTimer += Time.deltaTime;
        if (stuckTimer >= stuckTimeout)
        {
            PickNewWanderDestination();
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= waypointReachDistance)
        {
            waitTimer += Time.deltaTime;
            if (waitTimer >= waitTimeAtPoint)
            {
                PickNewWanderDestination();
            }
        }
    }

    private void PickNewWanderDestination()
    {
        waitTimer = 0f;
        stuckTimer = 0f;

        for (int attempt = 0; attempt < 15; attempt++)
        {
            Vector3 randomOffset = Random.insideUnitSphere * wanderRadius;
            randomOffset.y = 0f;
            Vector3 candidate = transform.position + randomOffset;

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
            {
                float dist = Vector3.Distance(transform.position, hit.position);
                if (dist >= minWanderDistance)
                {
                    NavMeshPath path = new NavMeshPath();
                    if (agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
                    {
                        agent.SetDestination(hit.position);
                        hasWanderDestination = true;
                        return;
                    }
                }
            }
        }

        hasWanderDestination = false;
        waitTimer = -1.0f;
    }

    private void UpdateChase()
    {
        if (targetPlayer == null)
        {
            EnterPatrolState();
            return;
        }

        agent.isStopped = false;
        agent.speed = chaseSpeed;
        agent.SetDestination(targetPlayer.position);
    }

    private void UpdateAttack()
    {
        if (targetPlayer == null)
        {
            EnterPatrolState();
            return;
        }

        agent.isStopped = true;
        FaceTarget(targetPlayer.position);

        float distanceToPlayer = Vector3.Distance(transform.position, targetPlayer.position);
        if (distanceToPlayer > attackRange * 1.15f)
        {
            currentState = State.Chase;
            agent.isStopped = false;
            return;
        }

        if (Time.time >= lastAttackTime + attackCooldown)
        {
            StartCoroutine(PerformAttack());
        }
    }

    private IEnumerator PerformAttack()
    {
        isAttacking = true;
        lastAttackTime = Time.time;

        if (animator != null)
        {
            animator.SetTrigger("Attack");
        }

        if (targetPlayer != null)
        {
            FaceTarget(targetPlayer.position);
        }
        yield return new WaitForSeconds(attackWindup);

        if (targetPlayer != null)
        {
            float dist = Vector3.Distance(transform.position, targetPlayer.position);
            if (dist <= attackRange + 0.5f)
            {
                ExecuteAttackDamage(targetPlayer.gameObject);
            }
        }

        isAttacking = false;
    }

    private void ExecuteAttackDamage(GameObject playerObj)
    {
        if (playerObj == null || !playerObj.CompareTag(targetTag)) return;

        PlayerHealth playerHealth = playerObj.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null)
        {
            playerHealth.TakeDamage(attackDamage);
        }
        else
        {
            Debug.LogWarning($"[EnemyAI] {playerObj.name} に PlayerHealth コンポーネントが見つかりませんでした。");
        }
    }

    private bool CheckCanDetectPlayer()
    {
        GameObject[] players = GameObject.FindGameObjectsWithTag(targetTag);
        if (players == null || players.Length == 0) return false;

        Vector3 eyeOrigin = transform.position + Vector3.up * eyeHeight;

        foreach (GameObject p in players)
        {
            if (p == null) continue;

            Vector3 targetPoint = p.transform.position + Vector3.up * 1.0f;
            Collider col = p.GetComponent<Collider>();
            if (col != null)
            {
                targetPoint = col.bounds.center;
            }

            Vector3 toTarget = targetPoint - eyeOrigin;
            float distance = toTarget.magnitude;
            float flatDistance = Vector3.Distance(
                new Vector3(transform.position.x, 0f, transform.position.z),
                new Vector3(p.transform.position.x, 0f, p.transform.position.z)
            );

            // 近接気配範囲内（360度）か、視界距離内かをチェック
            bool isWithinProximity = flatDistance <= proximityDetectRadius;
            if (!isWithinProximity && distance > viewDistance) continue;

            // 近接範囲より遠い場合のみ、正面の視野角判定を行う
            if (!isWithinProximity)
            {
                Vector3 flatForward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
                Vector3 flatDir = new Vector3(toTarget.x, 0f, toTarget.z).normalized;
                if (flatForward.sqrMagnitude > 0.001f && flatDir.sqrMagnitude > 0.001f)
                {
                    float angle = Vector3.Angle(flatForward, flatDir);
                    if (angle > viewAngle * 0.5f) continue;
                }
            }

            // 遮蔽物判定（壁の向こう側には反応しないようにする）
            Vector3 dirNormalized = toTarget / distance;
            if (Physics.Raycast(eyeOrigin, dirNormalized, out RaycastHit hit, distance, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform == p.transform || hit.transform.IsChildOf(p.transform))
                {
                    targetPlayer = p.transform;
                    return true;
                }
            }
            else
            {
                targetPlayer = p.transform;
                return true;
            }
        }

        return false;
    }

    private void FaceTarget(Vector3 destination)
    {
        Vector3 direction = destination - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * 10f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 eyeOrigin = transform.position + Vector3.up * eyeHeight;

        // 徘徊半径（水色）
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, wanderRadius);

        // 視界距離（黄色）
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(eyeOrigin, viewDistance);

        // 全方位気配検知距離（緑色）
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, proximityDetectRadius);

        // 攻撃範囲（赤色）
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);

        // 視野角ライン
        Gizmos.color = new Color(1f, 0.8f, 0f, 0.9f);
        Vector3 leftDir = Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward;
        Vector3 rightDir = Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward;
        Gizmos.DrawRay(eyeOrigin, leftDir * viewDistance);
        Gizmos.DrawRay(eyeOrigin, rightDir * viewDistance);
    }
}