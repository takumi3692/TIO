using UnityEngine;
using UnityEngine.AI;

public class EnemyHealth : MonoBehaviour
{
    [Header("Health Settings")]
    [SerializeField] private int maxHealth = 100;

    [Header("Death Settings")]
    [SerializeField] private string brokenTriggerName = "Broken";
    [SerializeField] private bool keepCorpse = true;         // 死体を残し続ける
    [SerializeField] private float destroyDelay = 10.0f;     // keepCorpseがfalseのときの消滅時間
    [SerializeField] private bool disableColliderOnDeath = true; // 死体に引っかからないようにする

    private int currentHealth;
    private bool isDead = false;
    private Animator animator;
    private NavMeshAgent agent;
    private EnemyAIController aiController;
    private Collider[] colliders;

    private void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        agent = GetComponent<NavMeshAgent>();
        aiController = GetComponent<EnemyAIController>();
        colliders = GetComponentsInChildren<Collider>();
    }

    private void Start()
    {
        currentHealth = maxHealth;
    }

    public void TakeDamage(int damage)
    {
        if (isDead || currentHealth <= 0) return;

        currentHealth -= damage;

        Debug.Log(
            gameObject.name + " HP: " +
            currentHealth + " / " + maxHealth
        );

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    private void Die()
    {
        isDead = true;
        Debug.Log(gameObject.name + " を倒しました！");

        if (aiController != null)
        {
            aiController.enabled = false;
        }

        if (agent != null)
        {
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
            }
            agent.enabled = false;
        }

        if (disableColliderOnDeath && colliders != null)
        {
            foreach (Collider col in colliders)
            {
                if (col != null) col.enabled = false;
            }
        }

        if (animator != null && !string.IsNullOrEmpty(brokenTriggerName))
        {
            animator.ResetTrigger("Attack");
            animator.SetTrigger(brokenTriggerName);
        }

        if (!keepCorpse)
        {
            Destroy(gameObject, destroyDelay);
        }
    }
}