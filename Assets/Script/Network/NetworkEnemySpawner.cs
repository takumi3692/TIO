using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.AI;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(EnemySpawner))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkEnemySpawner : NetworkBehaviour
{
    private EnemySpawner _spawner;

    private FieldInfo _enemyPrefabsField;
    private FieldInfo _spawnPointsField;
    private FieldInfo _spawnCountField;
    private FieldInfo _avoidDuplicateField;
    private FieldInfo _sampleRadiusField;

    private bool _hasSpawnedEnemies = false;

    private void Awake()
    {
        _spawner = GetComponent<EnemySpawner>();

        // ローカルのEnemySpawner.Start()による二重Instantiateを防止
        if (_spawner != null)
        {
            _spawner.enabled = false;
        }

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _enemyPrefabsField = typeof(EnemySpawner).GetField("enemyPrefabs", flags);
        _spawnPointsField = typeof(EnemySpawner).GetField("spawnPoints", flags);
        _spawnCountField = typeof(EnemySpawner).GetField("spawnCount", flags);
        _avoidDuplicateField = typeof(EnemySpawner).GetField("avoidDuplicateSpawnPoints", flags);
        _sampleRadiusField = typeof(EnemySpawner).GetField("navMeshSampleRadius", flags);
    }

    public override void Spawned()
    {
        if (!HasStateAuthority || _hasSpawnedEnemies) return;
        _hasSpawnedEnemies = true;
        SpawnEnemiesNetworked();
    }

    private void SpawnEnemiesNetworked()
    {
        if (_spawner == null || Runner == null) return;

        GameObject[] enemyPrefabs = _enemyPrefabsField?.GetValue(_spawner) as GameObject[];
        Transform[] spawnPoints = _spawnPointsField?.GetValue(_spawner) as Transform[];
        int spawnCount = (_spawnCountField != null) ? (int)_spawnCountField.GetValue(_spawner) : 5;
        bool avoidDuplicate = (_avoidDuplicateField != null) && (bool)_avoidDuplicateField.GetValue(_spawner);
        float sampleRadius = (_sampleRadiusField != null) ? (float)_sampleRadiusField.GetValue(_spawner) : 3.0f;

        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            Debug.LogWarning("[NetworkEnemySpawner] enemyPrefabs が設定されていません。");
            return;
        }

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogWarning("[NetworkEnemySpawner] spawnPoints が設定されていません。");
            return;
        }

        List<Transform> availablePoints = new List<Transform>(spawnPoints);
        int countToSpawn = avoidDuplicate
            ? Mathf.Min(spawnCount, availablePoints.Count)
            : spawnCount;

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
                chosenPoint = spawnPoints[Random.Range(0, spawnPoints.Length)];
            }

            if (chosenPoint == null) continue;

            GameObject prefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            if (prefab == null) continue;

            if (prefab.GetComponent<NetworkObject>() == null)
            {
                Debug.LogError($"[NetworkEnemySpawner] 敵プレハブ '{prefab.name}' に NetworkObject が付いていません！");
                continue;
            }

            Vector3 spawnPos = chosenPoint.position;
            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, sampleRadius, NavMesh.AllAreas))
            {
                spawnPos = hit.position;
            }

            Runner.Spawn(prefab, spawnPos, chosenPoint.rotation);
        }
    }
}