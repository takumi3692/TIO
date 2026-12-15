using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class EnemyHealth : MonoBehaviour
{
    [Header("Health Settings")]
    [SerializeField] private int maxHealth = 100;

    [Header("Hit Effect Settings")]
    [SerializeField] private ParticleSystem hitParticlePrefab;
    [SerializeField] private Transform hitEffectPoint;
    [SerializeField] private float hitFlashDuration = 0.08f;
    [SerializeField] private Color hitFlashColor = Color.white;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip hitClip;

    [Header("Broken / Death Effect Settings")]
    [SerializeField] private ParticleSystem breakParticlePrefab; // 壊れた瞬間のエフェクトプレファブ
    [SerializeField] private Transform breakEffectPoint;        // 発生位置（未設定なら敵の中心付近）
    [SerializeField] private AudioClip breakClip;               // 壊れたときの効果音

    [Header("Death Settings")]
    [SerializeField] private string brokenTriggerName = "Broken";
    [SerializeField] private bool keepCorpse = true;
    [SerializeField] private float destroyDelay = 10.0f;
    [SerializeField] private bool disableColliderOnDeath = true;

    private int currentHealth;
    private bool isDead = false;
    private Animator animator;
    private NavMeshAgent agent;
    private EnemyAIController aiController;
    private Collider[] colliders;

    private Renderer[] renderers;
    private List<Material[]> originalMaterialsList = new List<Material[]>();
    private Coroutine flashCoroutine;

    private void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        agent = GetComponent<NavMeshAgent>();
        aiController = GetComponent<EnemyAIController>();
        colliders = GetComponentsInChildren<Collider>();

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        renderers = GetComponentsInChildren<Renderer>();
        if (renderers != null)
        {
            foreach (Renderer r in renderers)
            {
                if (r != null)
                {
                    originalMaterialsList.Add(r.sharedMaterials);
                }
            }
        }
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

        PlayHitEffect();

        if (currentHealth <= 0)
        {
            isDead = true;
            Die();
        }
    }

    private void PlayHitEffect()
    {
        if (hitParticlePrefab != null)
        {
            Vector3 spawnPos = hitEffectPoint != null
                ? hitEffectPoint.position
                : transform.position + Vector3.up * 1.2f;

            ParticleSystem fx = Instantiate(hitParticlePrefab, spawnPos, Quaternion.identity);
            fx.Play();

            var main = fx.main;
            float lifeTime = main.duration + main.startLifetime.constantMax + 0.5f;
            Destroy(fx.gameObject, lifeTime);
        }

        if (audioSource != null && hitClip != null)
        {
            audioSource.PlayOneShot(hitClip);
        }

        if (renderers != null && renderers.Length > 0)
        {
            if (flashCoroutine != null)
            {
                StopCoroutine(flashCoroutine);
            }
            flashCoroutine = StartCoroutine(HitFlashRoutine());
        }
    }

    private void PlayBreakEffect()
    {
        if (breakParticlePrefab != null)
        {
            Vector3 spawnPos = breakEffectPoint != null
                ? breakEffectPoint.position
                : transform.position + Vector3.up * 1.0f;

            ParticleSystem fx = Instantiate(breakParticlePrefab, spawnPos, Quaternion.identity);
            fx.Play();

            var main = fx.main;
            float lifeTime = main.duration + main.startLifetime.constantMax + 0.5f;
            Destroy(fx.gameObject, lifeTime);
        }

        if (audioSource != null && breakClip != null)
        {
            audioSource.PlayOneShot(breakClip);
        }
    }

    private IEnumerator HitFlashRoutine()
    {
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;

            Material[] flashMats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < flashMats.Length; i++)
            {
                Material matCopy = new Material(r.sharedMaterials[i]);
                if (matCopy.HasProperty("_BaseColor"))
                {
                    matCopy.SetColor("_BaseColor", hitFlashColor);
                }
                if (matCopy.HasProperty("_Color"))
                {
                    matCopy.SetColor("_Color", hitFlashColor);
                }
                flashMats[i] = matCopy;
            }
            r.materials = flashMats;
        }

        yield return new WaitForSeconds(hitFlashDuration);

        for (int i = 0; i < renderers.CountSafe(); i++)
        {
            Renderer r = renderers[i];
            if (r != null && i < originalMaterialsList.Count)
            {
                r.sharedMaterials = originalMaterialsList[i];
            }
        }

        flashCoroutine = null;
    }

    private void Die()
    {
        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
            flashCoroutine = null;
        }

        for (int i = 0; i < renderers.CountSafe(); i++)
        {
            Renderer r = renderers[i];
            if (r != null && i < originalMaterialsList.Count)
            {
                r.sharedMaterials = originalMaterialsList[i];
            }
        }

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

        // 壊れた瞬間のエフェクトを再生
        PlayBreakEffect();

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

internal static class ArrayExtensions
{
    public static int CountSafe<T>(this T[] array)
    {
        return array != null ? array.Length : 0;
    }
}