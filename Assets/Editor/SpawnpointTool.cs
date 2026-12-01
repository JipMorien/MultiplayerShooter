using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu: Tools > Create Spawnpoints
// Kopieert de bestaande Spawnpoint naar vrije plekken op de vloer,
// zo ver mogelijk uit elkaar. Ctrl+Z maakt het ongedaan.
public static class SpawnpointTool
{
    private const int ExtraSpawnpoints = 4;
    private const int GridSize = 9;

    [MenuItem("Tools/Create Spawnpoints")]
    private static void CreateSpawnpoints()
    {
        GameObject original = GameObject.FindGameObjectWithTag("Respawn");
        GameObject level = GameObject.Find("Level");

        if (original == null || level == null)
        {
            Debug.LogError("Spawnpoint (tag Respawn) of Level niet gevonden.");
            return;
        }

        // Vloerhoogte = wat onder de bestaande spawnpoint ligt.
        float floorY = original.transform.position.y - 1f;
        if (Physics.Raycast(original.transform.position, Vector3.down, out RaycastHit floorHit, 10f))
        {
            floorY = floorHit.point.y;
        }

        Bounds bounds = GetBounds(level);

        // Kandidaten: raster over het level, alleen plekken met vloer en ruimte.
        List<Vector3> candidates = new List<Vector3>();

        for (int x = 1; x < GridSize - 1; x++)
        {
            for (int z = 1; z < GridSize - 1; z++)
            {
                Vector3 top = new Vector3(
                    Mathf.Lerp(bounds.min.x, bounds.max.x, x / (GridSize - 1f)),
                    bounds.max.y + 5f,
                    Mathf.Lerp(bounds.min.z, bounds.max.z, z / (GridSize - 1f))
                );

                if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, bounds.size.y + 20f))
                    continue;

                // Bovenop een muur of kist telt niet.
                if (Mathf.Abs(hit.point.y - floorY) > 0.5f)
                    continue;

                Vector3 spawn = hit.point + Vector3.up;

                bool blocked = Physics.CheckCapsule(
                    hit.point + Vector3.up * 0.6f,
                    hit.point + Vector3.up * 1.6f,
                    0.5f
                );

                if (!blocked)
                {
                    candidates.Add(spawn);
                }
            }
        }

        // Steeds de plek kiezen die het verst van alle gekozen plekken ligt.
        List<Vector3> chosen = new List<Vector3> { original.transform.position };

        for (int i = 0; i < ExtraSpawnpoints && candidates.Count > 0; i++)
        {
            Vector3 best = candidates[0];
            float bestDistance = -1f;

            foreach (Vector3 candidate in candidates)
            {
                float nearest = float.MaxValue;
                foreach (Vector3 c in chosen)
                {
                    nearest = Mathf.Min(nearest, Vector3.Distance(candidate, c));
                }

                if (nearest > bestDistance)
                {
                    bestDistance = nearest;
                    best = candidate;
                }
            }

            chosen.Add(best);
            candidates.Remove(best);

            GameObject copy = Object.Instantiate(original, original.transform.parent);
            copy.name = "Spawnpoint (" + (i + 1) + ")";

            // Kijk richting het midden van de map.
            Vector3 toCenter = bounds.center - best;
            toCenter.y = 0f;

            copy.transform.SetPositionAndRotation(
                best,
                toCenter != Vector3.zero ? Quaternion.LookRotation(toCenter) : Quaternion.identity
            );

            Undo.RegisterCreatedObjectUndo(copy, "Create Spawnpoints");
        }

        EditorSceneManager.MarkSceneDirty(original.scene);
        Debug.Log((chosen.Count - 1) + " spawnpoints gemaakt. Vergeet niet de scene op te slaan.");
    }

    private static Bounds GetBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        Bounds bounds = new Bounds(root.transform.position, Vector3.zero);

        foreach (Renderer r in renderers)
        {
            bounds.Encapsulate(r.bounds);
        }

        return bounds;
    }
}
