using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(EnemySpawner))]
public class NetworkEnemySpawner : MonoBehaviour
{
    private EnemySpawner _spawner;

    private void Awake()
    {
        _spawner = GetComponent<EnemySpawner>();
        if (_spawner != null)
        {
            // 友達のEnemySpawnerがローカルで二重生成するのを防ぐ
            _spawner.enabled = false;
        }
    }

    private IEnumerator Start()
    {
        if (_spawner == null)
        {
            Debug.LogError("[NetworkEnemySpawner] 同じオブジェクトに EnemySpawner が見つかりません！");
            yield break;
        }

        // ネットワーク接続が確立するまで最大2秒待機
        float wait = 2.0f;
        while (wait > 0f && (NetworkManager.Instance == null || NetworkManager.Instance.Runner == null || !NetworkManager.Instance.Runner.IsRunning))
        {
            wait -= Time.deltaTime;
            yield return null;
        }

        NetworkRunner runner = (NetworkManager.Instance != null) ? NetworkManager.Instance.Runner : null;

        // オフラインテスト時は元のEnemySpawnerをそのまま動かす
        if (runner == null || !runner.IsRunning)
        {
            _spawner.enabled = true;
            _spawner.SpawnEnemies();
            yield break;
        }

        // マルチプレイ時はホスト（Server）だけがスポーンする
        if (!runner.IsServer) yield break;

        yield return StartCoroutine(SpawnNetworkedEnemiesRoutine(runner));
    }

    private IEnumerator SpawnNetworkedEnemiesRoutine(NetworkRunner runner)
    {
        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var prefabsField = typeof(EnemySpawner).GetField("enemyPrefabs", flags);
        var pointsField = typeof(EnemySpawner).GetField("spawnPoints", flags);
        var countField = typeof(EnemySpawner).GetField("spawnCount", flags);
        var patrolField = typeof(EnemySpawner).GetField("sharedPatrolPoints", flags);
        var shuffleField = typeof(EnemySpawner).GetField("shufflePatrolStart", flags);
        var duplicateField = typeof(EnemySpawner).GetField("avoidDuplicateSpawnPoints", flags);
        var radiusField = typeof(EnemySpawner).GetField("navMeshSampleRadius", flags);

        GameObject[] enemyPrefabs = prefabsField?.GetValue(_spawner) as GameObject[];
        Transform[] spawnPoints = pointsField?.GetValue(_spawner) as Transform[];
        int spawnCount = (countField != null) ? (int)countField.GetValue(_spawner) : 5;
        Transform[] sharedPatrolPoints = patrolField?.GetValue(_spawner) as Transform[];
        bool shufflePatrolStart = (shuffleField != null) && (bool)shuffleField.GetValue(_spawner);
        bool avoidDuplicate = (duplicateField != null) && (bool)duplicateField.GetValue(_spawner);
        float navMeshRadius = (radiusField != null) ? (float)radiusField.GetValue(_spawner) : 3.0f;

        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            Debug.LogWarning("[NetworkEnemySpawner] EnemySpawner の Enemy Prefabs が空のためスポーンできません！");
            yield break;
        }

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogWarning("[NetworkEnemySpawner] EnemySpawner の Spawn Points が空のためスポーンできません！");
            yield break;
        }

        List<Transform> availablePoints = new List<Transform>();
        foreach (var pt in spawnPoints)
        {
            if (pt != null) availablePoints.Add(pt);
        }

        if (availablePoints.Count == 0)
        {
            Debug.LogWarning("[NetworkEnemySpawner] Spawn Points の中身がすべて None (Missing) です！");
            yield break;
        }

        int countToSpawn = avoidDuplicate ? Mathf.Min(spawnCount, availablePoints.Count) : spawnCount;
        int spawnedTotal = 0;

        for (int i = 0; i < countToSpawn; i++)
        {
            Transform chosenPoint;
            if (avoidDuplicate)
            {
                int index = Random.Range(0, availablePoints.Count);
                chosenPoint = availablePoints[index];
                availablePoints.RemoveAt(index);
            }
            else
            {
                chosenPoint = availablePoints[Random.Range(0, availablePoints.Count)];
            }

            GameObject prefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            if (prefab == null) continue;

            Vector3 spawnPos = chosenPoint.position;
            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, navMeshRadius, NavMesh.AllAreas))
            {
                spawnPos = hit.position;
            }

            GameObject spawned = null;
            NetworkObject netPrefab = prefab.GetComponent<NetworkObject>();
            if (netPrefab != null)
            {
                NetworkSpawnOp op = runner.SpawnAsync(netPrefab, spawnPos, chosenPoint.rotation);
                yield return op;

                if (op.Object != null)
                {
                    spawned = op.Object.gameObject;
                }
                else
                {
                    Debug.LogError($"[NetworkEnemySpawner] SpawnAsync に失敗しました（プレハブ '{prefab.name}' を確認してください）。");
                }
            }
            else
            {
                spawned = Instantiate(prefab, spawnPos, chosenPoint.rotation);
            }

            if (spawned == null) continue;
            spawnedTotal++;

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

        Debug.Log($"[NetworkEnemySpawner] スポーン完了: {spawnedTotal}体");
    }
}