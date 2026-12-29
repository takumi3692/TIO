using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;

[RequireComponent(typeof(ScrapSpawner))]
public class NetworkScrapSpawner : MonoBehaviour
{
    private ScrapSpawner _spawner;

    private void Awake()
    {
        _spawner = GetComponent<ScrapSpawner>();
        if (_spawner != null)
        {
            // 友達のScrapSpawnerが各端末でローカル生成するのを防ぐ
            _spawner.enabled = false;
        }
    }

    private IEnumerator Start()
    {
        if (_spawner == null)
        {
            Debug.LogError("[NetworkScrapSpawner] 同じオブジェクトに ScrapSpawner が見つかりません！");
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

        // オフラインテスト時は元のScrapSpawnerをそのまま動かす
        if (runner == null || !runner.IsRunning)
        {
            _spawner.enabled = true;
            _spawner.SpawnScraps();
            yield break;
        }

        // マルチプレイ時はホスト（Server）だけがスポーンする
        if (!runner.IsServer) yield break;

        yield return StartCoroutine(SpawnNetworkedScrapsRoutine(runner));
    }

    private IEnumerator SpawnNetworkedScrapsRoutine(NetworkRunner runner)
    {
        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var pointsField = typeof(ScrapSpawner).GetField("spawnPoints", flags);
        var prefabsField = typeof(ScrapSpawner).GetField("scrapPrefabs", flags);
        var countField = typeof(ScrapSpawner).GetField("spawnCount", flags);
        var duplicateField = typeof(ScrapSpawner).GetField("allowDuplicatePoints", flags);

        List<Transform> rawPoints = pointsField?.GetValue(_spawner) as List<Transform>;
        List<GameObject> rawPrefabs = prefabsField?.GetValue(_spawner) as List<GameObject>;
        int spawnCount = (countField != null) ? (int)countField.GetValue(_spawner) : 5;
        bool allowDuplicatePoints = (duplicateField != null) && (bool)duplicateField.GetValue(_spawner);

        List<Transform> availablePoints = new List<Transform>();
        if (rawPoints != null)
        {
            foreach (var pt in rawPoints)
            {
                if (pt != null) availablePoints.Add(pt);
            }
        }

        List<GameObject> validPrefabs = new List<GameObject>();
        if (rawPrefabs != null)
        {
            foreach (var pf in rawPrefabs)
            {
                if (pf != null) validPrefabs.Add(pf);
            }
        }

        if (availablePoints.Count == 0 || validPrefabs.Count == 0)
        {
            Debug.LogWarning("[NetworkScrapSpawner] ScrapSpawner の spawnPoints または scrapPrefabs が空（または全てNone）です！");
            yield break;
        }

        if (!allowDuplicatePoints)
        {
            ShuffleList(availablePoints);
        }

        int targetCount = allowDuplicatePoints
            ? spawnCount
            : Mathf.Min(spawnCount, availablePoints.Count);

        int spawnedTotal = 0;

        for (int i = 0; i < targetCount; i++)
        {
            if (runner == null || !runner.IsRunning) yield break;

            Transform chosenPoint = allowDuplicatePoints
                ? availablePoints[Random.Range(0, availablePoints.Count)]
                : availablePoints[i];

            GameObject prefab = validPrefabs[Random.Range(0, validPrefabs.Count)];
            if (chosenPoint == null || prefab == null) continue;

            NetworkObject netPrefab = prefab.GetComponent<NetworkObject>();
            if (netPrefab != null)
            {
                NetworkSpawnOp op = runner.SpawnAsync(netPrefab, chosenPoint.position, chosenPoint.rotation);
                yield return op;

                if (runner == null || !runner.IsRunning) yield break;

                if (op.Object != null)
                {
                    spawnedTotal++;
                }
                else
                {
                    Debug.LogError($"[NetworkScrapSpawner] SpawnAsync に失敗しました（プレハブ '{prefab.name}' を確認してください）。");
                }
            }
            else
            {
                Debug.LogWarning($"[NetworkScrapSpawner] '{prefab.name}' に NetworkObject が付いていないためローカル生成しました（他プレイヤーには見えません）。");
                Instantiate(prefab, chosenPoint.position, chosenPoint.rotation);
                spawnedTotal++;
            }
        }

        Debug.Log($"[NetworkScrapSpawner] スポーン完了: {spawnedTotal}個");
    }

    private void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int randomIndex = Random.Range(0, i + 1);
            (list[i], list[randomIndex]) = (list[randomIndex], list[i]);
        }
    }
}