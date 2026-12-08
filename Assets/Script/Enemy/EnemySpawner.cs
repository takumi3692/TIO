using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class EnemySpawner : MonoBehaviour
{
    [Header("スポーン対象")]
    [SerializeField] private GameObject[] enemyPrefabs; // ランダムに選ぶ敵プレファブ
    [SerializeField] private Transform[] spawnPoints;   // スポーン候補地点
    [SerializeField] private int spawnCount = 5;        // 出現させる数

    [Header("巡回ポイント共有設定")]
    [SerializeField] private Transform[] sharedPatrolPoints; // スポーンした敵に渡す巡回地点
    [SerializeField] private bool shufflePatrolStart = true;

    [Header("配置調整")]
    [SerializeField] private bool avoidDuplicateSpawnPoints = true;
    [SerializeField] private float navMeshSampleRadius = 3.0f;

    private void Start()
    {
        SpawnEnemies();
    }

    public void SpawnEnemies()
    {
        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            Debug.LogWarning("[EnemySpawner] enemyPrefabs が設定されていません。");
            return;
        }

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogWarning("[EnemySpawner] spawnPoints が設定されていません。");
            return;
        }

        List<Transform> availablePoints = new List<Transform>(spawnPoints);
        int countToSpawn = avoidDuplicateSpawnPoints
            ? Mathf.Min(spawnCount, availablePoints.Count)
            : spawnCount;

        for (int i = 0; i < countToSpawn; i++)
        {
            Transform chosenPoint;
            if (avoidDuplicateSpawnPoints)
            {
                int index = Random.Range(0, availablePoints.Count);
                chosenPoint = availablePoints[index];
                availablePoints.RemoveAt(index);
            }
            else
            {
                chosenPoint = spawnPoints[Random.Range(0, spawnPoints.Length)];
            }

            if (chosenPoint == null) continue;

            GameObject prefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            if (prefab == null) continue;

            Vector3 spawnPos = chosenPoint.position;
            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
            {
                spawnPos = hit.position;
            }

            GameObject spawned = Instantiate(prefab, spawnPos, chosenPoint.rotation);

            EnemyAIController ai = spawned.GetComponent<EnemyAIController>();
            if (ai != null && sharedPatrolPoints != null && sharedPatrolPoints.Length > 0)
            {
                Transform[] pointsForEnemy = sharedPatrolPoints;
                if (shufflePatrolStart)
                {
                    int offset = Random.Range(0, sharedPatrolPoints.Length);
                    pointsForEnemy = new Transform[sharedPatrolPoints.Length];
                    for (int p = 0; p < sharedPatrolPoints.Length; p++)
                    {
                        pointsForEnemy[p] = sharedPatrolPoints[(p + offset) % sharedPatrolPoints.Length];
                    }
                }
                ai.SetPatrolPointsIfEmpty(pointsForEnemy);
            }
        }
    }
}