using System.Collections.Generic;
using UnityEngine;

public class ScrapSpawner : MonoBehaviour
{
    [Header("湧きポイント一覧")]
    [SerializeField] private List<Transform> spawnPoints = new List<Transform>();

    [Header("召喚するスクラップのPrefab一覧")]
    [SerializeField] private List<GameObject> scrapPrefabs = new List<GameObject>();

    [Header("召喚数と重複設定")]
    [SerializeField] private int spawnCount = 5;
    [SerializeField] private bool allowDuplicatePoints = false; // falseにすると同じ場所に2個以上湧かない

    [Header("Sceneビュー表示用")]
    [SerializeField] private float gizmoRadius = 0.25f;

    private void Start()
    {
        SpawnScraps();
    }

    public void SpawnScraps()
    {
        if (spawnPoints.Count == 0 || scrapPrefabs.Count == 0)
        {
            Debug.LogWarning("ScrapSpawner: spawnPoints または scrapPrefabs が空です！");
            return;
        }

        // 湧きポイントのリストをコピーしてシャッフル（重複防止用）
        List<Transform> availablePoints = new List<Transform>(spawnPoints);
        if (!allowDuplicatePoints)
        {
            ShuffleList(availablePoints);
        }

        int targetCount = allowDuplicatePoints
            ? spawnCount
            : Mathf.Min(spawnCount, availablePoints.Count);

        for (int i = 0; i < targetCount; i++)
        {
            Transform chosenPoint = allowDuplicatePoints
                ? spawnPoints[Random.Range(0, spawnPoints.Count)]
                : availablePoints[i];

            if (chosenPoint == null) continue;

            GameObject prefab = scrapPrefabs[Random.Range(0, scrapPrefabs.Count)];
            if (prefab == null) continue;

            Instantiate(prefab, chosenPoint.position, chosenPoint.rotation);
        }
    }

    private void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int randomIndex = Random.Range(0, i + 1);
            (list[i], list[randomIndex]) = (list[randomIndex], list[i]);
        }
    }

    private void OnDrawGizmos()
    {
        if (spawnPoints == null) return;

        Gizmos.color = Color.cyan;
        foreach (Transform point in spawnPoints)
        {
            if (point == null) continue;
            Gizmos.DrawWireSphere(point.position, gizmoRadius);
            Gizmos.DrawLine(point.position, point.position + point.forward * 0.5f);
        }
    }
}