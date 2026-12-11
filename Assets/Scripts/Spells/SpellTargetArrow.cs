using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The arrow that hangs over something a spell can be cast on, slowly turning.
/// Made by PieceSpellcaster while a spell is being aimed - there's nothing to
/// set up. It has no collider, so clicks pass through it.
/// </summary>
public class SpellTargetArrow : MonoBehaviour
{
    private static Mesh builtInMesh;

    private Transform target;
    private float gap;
    private float spinSpeed;
    private Material builtInMaterial;

    // Without a prefab, the arrow is a plain one built here, size units tall.
    // A prefab should point down, with its pivot at its tip.
    public static SpellTargetArrow Create(Transform target, GameObject prefab, Color color, float size, float gap, float spinSpeed)
    {
        GameObject arrowObject = prefab != null ? Instantiate(prefab) : new GameObject("Spell Target Arrow");
        SpellTargetArrow arrow = arrowObject.AddComponent<SpellTargetArrow>();

        if (prefab != null)
        {
            arrowObject.transform.localScale *= size;

            foreach (Collider part in arrowObject.GetComponentsInChildren<Collider>())
            {
                part.enabled = false;
            }
        }
        else
        {
            arrowObject.transform.localScale = Vector3.one * size;
            arrow.AddBuiltInModel(color);
        }

        arrow.target = target;
        arrow.gap = gap;
        arrow.spinSpeed = spinSpeed;
        arrow.Follow();
        return arrow;
    }

    private void LateUpdate()
    {
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        Follow();
    }

    private void OnDestroy()
    {
        if (builtInMaterial != null)
        {
            Destroy(builtInMaterial);
        }
    }

    // Stays just above the top of the target's model, wherever that is.
    private void Follow()
    {
        if (target == null)
        {
            return;
        }

        Vector3 position = target.position;

        if (PiecePivotUtility.TryGetModelBounds(target, out Bounds bounds))
        {
            position = PiecePivotUtility.TopCenter(bounds);
        }

        transform.position = position + Vector3.up * gap;
    }

    private void AddBuiltInModel(Color color)
    {
        if (builtInMesh == null)
        {
            builtInMesh = BuildMesh();
        }

        gameObject.AddComponent<MeshFilter>().sharedMesh = builtInMesh;

        // A shader every build includes, showing flat colour without needing
        // any light. Depth writing is switched on so the arrow's own back
        // faces stay behind its front ones.
        builtInMaterial = new Material(Shader.Find("Hidden/Internal-Colored"));
        builtInMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        builtInMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        builtInMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        builtInMaterial.SetInt("_ZWrite", 1);
        builtInMaterial.color = color;
        builtInMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        gameObject.AddComponent<MeshRenderer>().sharedMaterial = builtInMaterial;
    }

    // A downward arrow one unit tall, tip at the origin: a four-sided point
    // under a square shaft. Each side is shaded differently, so the turning
    // can be seen.
    private static Mesh BuildMesh()
    {
        List<Vector3> vertices = new();
        List<Color> colors = new();
        List<int> triangles = new();

        void AddTriangle(Vector3 a, Vector3 b, Vector3 c, float shade)
        {
            foreach (Vector3 corner in new[] { a, b, c })
            {
                triangles.Add(vertices.Count);
                vertices.Add(corner);
                colors.Add(new Color(shade, shade, shade, 1f));
            }
        }

        Vector3[] Square(float halfWidth, float height) => new[]
        {
            new Vector3(-halfWidth, height, -halfWidth),
            new Vector3(halfWidth, height, -halfWidth),
            new Vector3(halfWidth, height, halfWidth),
            new Vector3(-halfWidth, height, halfWidth)
        };

        Vector3[] head = Square(0.35f, 0.5f);
        Vector3[] shaftBottom = Square(0.13f, 0.5f);
        Vector3[] shaftTop = Square(0.13f, 1f);
        float[] shades = { 1f, 0.75f, 0.55f, 0.75f };

        for (int side = 0; side < 4; side++)
        {
            int next = (side + 1) % 4;

            AddTriangle(Vector3.zero, head[side], head[next], shades[side]);
            AddTriangle(shaftBottom[side], shaftTop[side], shaftTop[next], shades[side]);
            AddTriangle(shaftBottom[side], shaftTop[next], shaftBottom[next], shades[side]);
        }

        // The head's flat top and the shaft's cap.
        foreach (Vector3[] face in new[] { head, shaftTop })
        {
            AddTriangle(face[0], face[1], face[2], 0.9f);
            AddTriangle(face[0], face[2], face[3], 0.9f);
        }

        Mesh mesh = new() { name = "Spell Target Arrow" };
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}
