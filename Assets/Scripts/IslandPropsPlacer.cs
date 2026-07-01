using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class IslandPropsPlacer : MonoBehaviour
{
    [Header("Tree Prefabs")]
    public GameObject[] treePrefabs;

    [Header("Placement Settings")]
    [Range(0f, 1f)] public float density = 0.5f;
    public float minDistanceBetweenTrees = 0.5f; 
    [Range(0f, 0.45f)] public float edgeSafeMargin = 0.2f; 

    [Header("Randomization")]
    public float minScale = 0.02f;
    public float maxScale = 0.04f;

    public void PlaceProps(GameObject islandInstance, Mesh mesh, float minHeight, float cliffThreshold)
    {
        if (treePrefabs == null || treePrefabs.Length == 0) return;

        Vector3[] vertices = mesh.vertices;
        Vector3[] normals = mesh.normals;
        int[] triangles = mesh.triangles;

        GameObject propsContainer = new("Trees_Container");
        propsContainer.transform.SetParent(islandInstance.transform);
        propsContainer.transform.localPosition = Vector3.zero;

        List<Vector3> placedPositions = new List<Vector3>();

        int triangleCount = triangles.Length / 3;
        int[] shuffledTriangles = GenerateShuffledIndices(triangleCount);

        foreach (int t in shuffledTriangles)
        {
            int i1 = triangles[t * 3];
            int i2 = triangles[t * 3 + 1];
            int i3 = triangles[t * 3 + 2];

            Vector3 v1 = vertices[i1];
            Vector3 v2 = vertices[i2];
            Vector3 v3 = vertices[i3];

            Vector3 n1 = normals[i1];
            Vector3 n2 = normals[i2];
            Vector3 n3 = normals[i3];

            if (n1.y >= cliffThreshold && n2.y >= cliffThreshold && n3.y >= cliffThreshold)
            {
                if (v1.y > minHeight && v2.y > minHeight && v3.y > minHeight)
                {
                    if (Random.value > density) continue;

                    Vector3 spawnPos = GetRandomPointInsideTriangle(v1, v2, v3, edgeSafeMargin);

                    if (IsTooCloseToOthers(spawnPos, placedPositions, minDistanceBetweenTrees)) continue;

                    SpawnTree(spawnPos, propsContainer.transform);
                    placedPositions.Add(spawnPos);
                }
            }
        }
    }

    private Vector3 GetRandomPointInsideTriangle(Vector3 v1, Vector3 v2, Vector3 v3, float margin)
    {
        float r1 = Random.Range(margin, 1f - margin * 2f);
        float r2 = Random.Range(margin, 1f - margin * 2f);
        
        if (r1 + r2 > 1f - margin) 
        {
            r1 = 1f - r1; 
            r2 = 1f - r2; 
        }

        return v1 + r1 * (v2 - v1) + r2 * (v3 - v1);
    }

    private void SpawnTree(Vector3 position, Transform parent)
    {
        GameObject prefab = treePrefabs[Random.Range(0, treePrefabs.Length)];
        
        GameObject tree = Instantiate(prefab, position, prefab.transform.rotation, parent);
        tree.transform.Rotate(Vector3.up, Random.Range(0f, 360f), Space.World);

        float randomScaleMultiplier = Random.Range(minScale, maxScale);
        tree.transform.localScale = prefab.transform.localScale * randomScaleMultiplier;
    }

    private bool IsTooCloseToOthers(Vector3 pos, List<Vector3> placedPositions, float minDistance)
    {
        float sqrMinDist = minDistance * minDistance;
        foreach (var placedPos in placedPositions)
        {
            if ((pos - placedPos).sqrMagnitude < sqrMinDist) return true;
        }
        return false;
    }

    private int[] GenerateShuffledIndices(int length)
    {
        int[] indices = new int[length];
        for (int i = 0; i < length; i++) indices[i] = i;

        for (int i = 0; i < length; i++)
        {
            int temp = indices[i];
            int randomIndex = Random.Range(i, length);
            indices[i] = indices[randomIndex];
            indices[randomIndex] = temp;
        }
        return indices;
    }
}
