using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A flat arrow that arcs from one point to another and ends in a wide
/// arrow-head, like the one that shows where a purchase will go. Made by
/// ShopTile while a purchase is being placed - there's nothing to set up.
/// It has no collider, so clicks pass through it.
/// </summary>
public class ShopArrow : MonoBehaviour
{
    private const int Samples = 32;

    private static readonly Vector3 LightDirection = new Vector3(0.4f, 0.9f, 0.3f).normalized;

    private Mesh mesh;
    private Material material;
    private float width;
    private float depth;
    private float headWidth;
    private float headLength;
    private Vector3 lastStart;
    private Vector3 lastEnd;
    private float lastArc;
    private bool hasShape;

    private readonly List<Vector3> vertices = new();
    private readonly List<Color> colors = new();
    private readonly List<int> triangles = new();

    // width: across the shaft. depth: how thick the flat shape is. The head
    // is headWidth across and headLength long.
    public static ShopArrow Create(Color color, float width, float depth, float headWidth, float headLength, int layer = 0)
    {
        ShopArrow arrow = new GameObject("Shop Arrow").AddComponent<ShopArrow>();
        // On the layer of what it points at, so the camera that draws that shows it.
        arrow.gameObject.layer = layer;
        arrow.width = width;
        arrow.depth = depth;
        arrow.headWidth = headWidth;
        arrow.headLength = headLength;

        arrow.mesh = new Mesh { name = "Shop Arrow" };
        arrow.gameObject.AddComponent<MeshFilter>().sharedMesh = arrow.mesh;

        // A shader every build includes, showing flat colour without needing
        // any light - the shading is in the mesh's own colours.
        arrow.material = new Material(Shader.Find("Hidden/Internal-Colored"));
        arrow.material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        arrow.material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        arrow.material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        arrow.material.SetInt("_ZWrite", 1);
        arrow.material.color = color;
        arrow.material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        arrow.gameObject.AddComponent<MeshRenderer>().sharedMaterial = arrow.material;
        return arrow;
    }

    private void OnDestroy()
    {
        if (mesh != null)
        {
            Destroy(mesh);
        }

        if (material != null)
        {
            Destroy(material);
        }
    }

    // Arcs from start to end, rising arc times the distance between them
    // above the straight line. Cheap to call every frame: nothing is rebuilt
    // unless an end has moved.
    public void SetEndpoints(Vector3 start, Vector3 end, float arc)
    {
        if (hasShape && (start - lastStart).sqrMagnitude < 0.000001f && (end - lastEnd).sqrMagnitude < 0.000001f && Mathf.Approximately(arc, lastArc))
        {
            return;
        }

        hasShape = true;
        lastStart = start;
        lastEnd = end;
        lastArc = arc;
        Build(start, end, arc);
    }

    // Where something is, t (0 to 1) of the way along the arc from start to
    // end - the same curve the arrow is drawn on, so a piece sent along it
    // follows the arrow.
    public static Vector3 PointOnArc(Vector3 start, Vector3 end, float arc, float t)
    {
        Vector3 control = (start + end) * 0.5f + Vector3.up * (Vector3.Distance(start, end) * arc);
        float s = 1f - t;
        return s * s * start + 2f * s * t * control + t * t * end;
    }

    private void Build(Vector3 start, Vector3 end, float arc)
    {
        vertices.Clear();
        colors.Clear();
        triangles.Clear();
        mesh.Clear();

        float distance = Vector3.Distance(start, end);

        if (distance < 0.01f)
        {
            return;
        }

        // Points along the curve, and how far along it each one is.
        Vector3[] points = new Vector3[Samples + 1];
        float[] along = new float[Samples + 1];

        for (int i = 0; i <= Samples; i++)
        {
            points[i] = PointOnArc(start, end, arc, i / (float)Samples);
            along[i] = i == 0 ? 0f : along[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        }

        float total = along[Samples];
        float head = Mathf.Min(headLength, total * 0.5f);
        float shaftEnd = total - head;

        // The shaft is the curve up to where the head starts.
        List<Vector3> shaft = new();

        for (int i = 0; i <= Samples; i++)
        {
            if (along[i] < shaftEnd)
            {
                shaft.Add(points[i]);
                continue;
            }

            float span = along[i] - along[i - 1];
            float k = span > 0f ? (shaftEnd - along[i - 1]) / span : 0f;
            shaft.Add(Vector3.Lerp(points[i - 1], points[i], k));
            break;
        }

        AddShaft(shaft);
        AddHead(shaft[shaft.Count - 1], end);

        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
    }

    // A flat band along the path: wide across (side), thin through (normal).
    private void AddShaft(List<Vector3> path)
    {
        for (int i = 0; i < path.Count - 1; i++)
        {
            GetFrame(path, i, out Vector3 sideA, out Vector3 normalA);
            GetFrame(path, i + 1, out Vector3 sideB, out Vector3 normalB);

            float halfWidth = width * 0.5f;
            float halfDepth = depth * 0.5f;

            // The four corners of the band's cross-section at each end.
            Vector3 topLeftA = path[i] - sideA * halfWidth + normalA * halfDepth;
            Vector3 topRightA = path[i] + sideA * halfWidth + normalA * halfDepth;
            Vector3 bottomRightA = path[i] + sideA * halfWidth - normalA * halfDepth;
            Vector3 bottomLeftA = path[i] - sideA * halfWidth - normalA * halfDepth;
            Vector3 topLeftB = path[i + 1] - sideB * halfWidth + normalB * halfDepth;
            Vector3 topRightB = path[i + 1] + sideB * halfWidth + normalB * halfDepth;
            Vector3 bottomRightB = path[i + 1] + sideB * halfWidth - normalB * halfDepth;
            Vector3 bottomLeftB = path[i + 1] - sideB * halfWidth - normalB * halfDepth;

            AddQuad(topLeftA, topRightA, topRightB, topLeftB, normalA);
            AddQuad(bottomLeftA, bottomRightA, bottomRightB, bottomLeftB, -normalA);
            AddQuad(topLeftA, bottomLeftA, bottomLeftB, topLeftB, -sideA);
            AddQuad(topRightA, bottomRightA, bottomRightB, topRightB, sideA);
        }
    }

    // A flat triangle, as thick as the shaft, from a wide base to the point.
    private void AddHead(Vector3 baseCenter, Vector3 tip)
    {
        Vector3 axis = (tip - baseCenter).normalized;
        Vector3 side = Vector3.Cross(axis, Vector3.up);

        if (side.sqrMagnitude < 0.0001f)
        {
            side = Vector3.right;
        }

        side.Normalize();
        Vector3 normal = Vector3.Cross(side, axis).normalized;

        Vector3 lift = normal * (depth * 0.5f);
        Vector3 left = baseCenter - side * (headWidth * 0.5f);
        Vector3 right = baseCenter + side * (headWidth * 0.5f);

        AddTriangle(left + lift, right + lift, tip + lift, normal);
        AddTriangle(left - lift, tip - lift, right - lift, -normal);

        // The three edges.
        AddQuad(left + lift, left - lift, right - lift, right + lift, -axis);
        AddQuad(left + lift, left - lift, tip - lift, tip + lift, -side);
        AddQuad(right + lift, right - lift, tip - lift, tip + lift, side);
    }

    // Which way is across the path, and which way is through it, at a point.
    private static void GetFrame(List<Vector3> path, int index, out Vector3 side, out Vector3 normal)
    {
        Vector3 tangent = (path[Mathf.Min(index + 1, path.Count - 1)] - path[Mathf.Max(index - 1, 0)]).normalized;
        side = Vector3.Cross(tangent, Vector3.up);

        if (side.sqrMagnitude < 0.0001f)
        {
            side = Vector3.right;
        }

        side.Normalize();
        normal = Vector3.Cross(side, tangent).normalized;
    }

    private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 faceNormal)
    {
        int first = vertices.Count;
        Color shade = Shade(faceNormal);

        foreach (Vector3 corner in new[] { a, b, c, d })
        {
            vertices.Add(corner);
            colors.Add(shade);
        }

        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }

    private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 faceNormal)
    {
        int first = vertices.Count;
        Color shade = Shade(faceNormal);

        foreach (Vector3 corner in new[] { a, b, c })
        {
            vertices.Add(corner);
            colors.Add(shade);
        }

        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
    }

    // Lighter on the side facing the light, so the edges read as solid.
    private static Color Shade(Vector3 normal)
    {
        float shade = 0.6f + 0.4f * (Vector3.Dot(normal, LightDirection) * 0.5f + 0.5f);
        return new Color(shade, shade, shade, 1f);
    }
}

/// <summary>
/// How a ShopArrow looks, as one block of settings to put on a component.
/// </summary>
[System.Serializable]
public class ArrowStyle
{
    public Color color = new Color(0.25f, 0.9f, 0.3f, 1f);

    [Tooltip("How wide the arrow's flat line is, in world units.")]
    [Min(0.01f)] public float width = 0.22f;

    [Tooltip("How thick the arrow is, from its top face to its underside.")]
    [Min(0.005f)] public float depth = 0.04f;

    [Tooltip("How wide the arrow-head is across its base.")]
    [Min(0.02f)] public float headWidth = 0.6f;

    [Tooltip("How long the arrow-head is, from its base to its point.")]
    [Min(0.05f)] public float headLength = 0.55f;

    [Tooltip("How much the arrow arcs, as a fraction of how far it travels.")]
    [Min(0f)] public float arc = 0.35f;

    public ShopArrow Create(int layer) => ShopArrow.Create(color, width, depth, headWidth, headLength, layer);
}
