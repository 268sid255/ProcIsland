using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using OG.ProceduralGeometry;
using System;



public class IslandGen : MonoBehaviour
{
    [Header("Generator Settings")]
    public Material islandMaterial;
    public string generatedObjectName = "Procedural_Island";

    [Header("Island Base Shape")]
    public int gridResolution = 60;
    public float cellSize = 1.0f;
    public float islandRadius = 22.0f;
    public float noiseScale = 0.02f;

    [Header("Terraces (Steps)")]
    public int terraceCount = 3;
    public float stepHeight = 1.8f;

    [Header("Water & Beach")]
    public float waterThreshold = 0.3f;
    public float beachDropDepth = 1.0f;

    [Header("Topology Smoothing")]
    [Range(0, 5)] public int cleanupIterations = 2;
    [Range(0, 15)] public int borderSmoothIterations = 10;
    [Range(0f, 1f)] public float borderSmoothFactor = 0.5f;

    [Header("Colors & Shading")]
    public float cliffThreshold = 0.8f;
    public float sandHeightThreshold = 0.3f;
    public Color grassColor = new Color(0.62f, 0.73f, 0.45f);     
    public Color rockColor = new Color(0.86f, 0.83f, 0.75f);     
    public Color sandColor = new Color(0.93f, 0.85f, 0.60f);        
    public Color underWaterSandColor = new Color(0.55f, 0.68f, 0.60f);

    private readonly HashSet<Face> _facesToExtrude = new();
    private readonly HashSet<Face> _facesToRemove = new();
    private readonly Dictionary<Edge, int> _edgeNeighborCount = new();
    private readonly Dictionary<Vertex, int> _totalCount = new();
    private readonly Dictionary<Vertex, int> _extrudeCount = new();
    private readonly List<Vertex> _boundaryVerts = new();
    private readonly Dictionary<Vertex, List<Vertex>> _boundaryNeighbors = new();
    private readonly Dictionary<Vertex, Vector3> _newPositions = new();

    private Vector2 _noiseOffset;
    private GameObject _currentIslandInstance;
    
    [Header("Dependencies")]
    public IslandPropsPlacer propPlacer;

    void Start()
    {
        Generate();
    }

    [ContextMenu("Generate Island")]
    public void Generate()
    {
        _noiseOffset = new Vector2(UnityEngine.Random.Range(-1000f, 1000f), UnityEngine.Random.Range(-1000f, 1000f));

        ProceduralGeometry geom = CreateBaseGeometry();
        if (geom == null) return;

        GenerateTerraces(geom);

        geom.Triangulate();
        Mesh mesh = geom.GenerateMesh();
        
        mesh.RecalculateNormals();
        ApplyVertexColors(mesh);

        CreateIslandGameObject(mesh);

        if (propPlacer != null)
        {
            propPlacer.PlaceProps(_currentIslandInstance, mesh, sandHeightThreshold, cliffThreshold);
        }
    }

    private void CreateIslandGameObject(Mesh mesh)
    {
        if (_currentIslandInstance != null)
        {
            if (Application.isPlaying) Destroy(_currentIslandInstance);
            else DestroyImmediate(_currentIslandInstance);
        }

        _currentIslandInstance = new GameObject(generatedObjectName);
        
        _currentIslandInstance.transform.SetParent(transform);
        _currentIslandInstance.transform.localPosition = Vector3.zero;

        MeshFilter meshFilter = _currentIslandInstance.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = _currentIslandInstance.AddComponent<MeshRenderer>();

        meshFilter.sharedMesh = mesh;
        
        if (islandMaterial != null)
        {
            meshRenderer.sharedMaterial = islandMaterial;
        }
        else
        {
            Debug.LogWarning("Island material is not assigned in the inspector!.");
        }
    } 
    private ProceduralGeometry CreateBaseGeometry()
    {
        ProceduralGeometry geom = ProceduralGeometry.SquareGrid(gridResolution, gridResolution, cellSize);
        Vector3 gridOffset = new(-gridResolution * cellSize * 0.5f, 0, -gridResolution * cellSize * 0.5f);
        
        foreach (var v in geom.Vertices) 
            v.position += gridOffset;

        geom.MarchingTriangles(
            v => GetSmoothShapeValue(v.position.x, v.position.z) - waterThreshold,
            out var negative, out var positive, out _, smoothEdges: true, minIslandVertices: 20);

        foreach (var f in negative) geom.Remove(f);
        if (positive.Count == 0) return null;

        foreach (var v in geom.Vertices)
        {
            float val = GetSmoothShapeValue(v.position.x, v.position.z);
            float slope = Mathf.InverseLerp(waterThreshold, waterThreshold + 0.1f, val);
            v.position.y = Mathf.Lerp(-beachDropDepth, 0f, slope);
        }

        return geom;
    }  

    private void GenerateTerraces(ProceduralGeometry geom)
    {
        HashSet<Face> currentTops = new(geom.Faces);

        for (int i = 1; i <= terraceCount; i++)
        {
            float layerProgress = (float)i / (terraceCount + 1);
            float layerThreshold = waterThreshold + (1.0f - waterThreshold) * layerProgress;

            _facesToExtrude.Clear();

            foreach (var face in currentTops)
            {
                if (IsFaceAboveThreshold(face, layerThreshold))
                    _facesToExtrude.Add(face);
            }

            if (_facesToExtrude.Count == 0) break;

            CleanupSelection(_facesToExtrude);

            if (_facesToExtrude.Count == 0) break;

            SmoothBorders(_facesToExtrude, currentTops);

            geom.Extrude(_facesToExtrude, Vector3.up * stepHeight);

            currentTops = new HashSet<Face>(_facesToExtrude); 
        }
    }
    private bool IsFaceAboveThreshold(Face face, float threshold)
    {
        foreach (var v in face.Vertices)
        {
            if (GetSmoothShapeValue(v.position.x, v.position.z) < threshold)
                return false;
        }
        return true;
    } 

    private void ApplyVertexColors(Mesh mesh)
    {
        Vector3[] vertices = mesh.vertices;
        Vector3[] normals = mesh.normals;
        Color[] colors = new Color[vertices.Length];

        for (int i = 0; i < vertices.Length; i++)
        {
            float posY = vertices[i].y;
            float normalY = normals[i].y;

            if (normalY < cliffThreshold)
            {
                colors[i] = rockColor; 
            }
            else
            {
                if (posY <= 0f)
                    colors[i] = underWaterSandColor;
                else if (posY <= sandHeightThreshold)
                    colors[i] = sandColor;
                else
                    colors[i] = grassColor;
            }
        }

        mesh.colors = colors;
    }

    private float GetSmoothShapeValue(float x, float z)
    {
        float dist = Mathf.Sqrt(x * x + z * z);
        float falloff = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1.0f - (dist / islandRadius)));

        float nx = (x + _noiseOffset.x) * noiseScale;
        float nz = (z + _noiseOffset.y) * noiseScale;

        float noise = Mathf.SmoothStep(0.2f, 0.8f, Mathf.PerlinNoise(nx, nz));

        return noise * falloff;
    }

    private void CleanupSelection(HashSet<Face> selection)
    {
        for (int iter = 0; iter < cleanupIterations; iter++)
        {
            _edgeNeighborCount.Clear();
            _facesToRemove.Clear();

            foreach (var face in selection)
            {
                var verts = new List<Vertex>(face.Vertices);
                for (int i = 0; i < verts.Count; i++)
                {
                    Edge edge = new Edge(verts[i], verts[(i + 1) % verts.Count]);
                    if (_edgeNeighborCount.ContainsKey(edge)) _edgeNeighborCount[edge]++;
                    else _edgeNeighborCount[edge] = 1;
                }
            }

            foreach (var face in selection)
            {
                int sharedEdges = 0;
                var verts = new List<Vertex>(face.Vertices);
                for (int i = 0; i < verts.Count; i++)
                {
                    Edge edge = new(verts[i], verts[(i + 1) % verts.Count]);
                    if (_edgeNeighborCount[edge] > 1) sharedEdges++;
                }

                if (sharedEdges < 2) 
                    _facesToRemove.Add(face);
            }

            foreach (var f in _facesToRemove) selection.Remove(f);
        }
    }

    private void SmoothBorders(HashSet<Face> facesToExtrude, HashSet<Face> currentTops)
    {
        if (borderSmoothIterations <= 0) return;

        _totalCount.Clear();
        _extrudeCount.Clear();
        _boundaryVerts.Clear();
        _boundaryNeighbors.Clear();

        foreach (var face in currentTops)
        {
            bool isExtruded = facesToExtrude.Contains(face);
            foreach (var v in face.Vertices)
            {
                if (!_totalCount.ContainsKey(v))
                {
                    _totalCount[v] = 0;
                    _extrudeCount[v] = 0;
                }
                _totalCount[v]++;
                if (isExtruded) _extrudeCount[v]++;
            }
        }

        foreach (var kvp in _totalCount)
        {
            Vertex v = kvp.Key;
            if (_extrudeCount[v] > 0 && _extrudeCount[v] < kvp.Value)
            {
                _boundaryVerts.Add(v);
                _boundaryNeighbors[v] = new List<Vertex>();
            }
        }

        foreach (var face in currentTops)
        {
            var verts = new List<Vertex>(face.Vertices);
            for (int j = 0; j < verts.Count; j++)
            {
                Vertex v1 = verts[j];
                Vertex v2 = verts[(j + 1) % verts.Count];

                if (_boundaryNeighbors.ContainsKey(v1) && _boundaryNeighbors.ContainsKey(v2))
                {
                    if (!_boundaryNeighbors[v1].Contains(v2)) _boundaryNeighbors[v1].Add(v2);
                    if (!_boundaryNeighbors[v2].Contains(v1)) _boundaryNeighbors[v2].Add(v1);
                }
            }
        }

        for (int iter = 0; iter < borderSmoothIterations; iter++)
        {
            _newPositions.Clear();
            foreach (var v in _boundaryVerts)
            {
                Vector3 sum = Vector3.zero;
                int count = _boundaryNeighbors[v].Count;
                
                if (count > 0)
                {
                    foreach (var n in _boundaryNeighbors[v]) sum += n.position;
                    Vector3 avg = sum / count;
                    avg.y = v.position.y;
                    _newPositions[v] = Vector3.Lerp(v.position, avg, borderSmoothFactor);
                }
            }
            foreach (var kvp in _newPositions) kvp.Key.position = kvp.Value;
        }
    }

    private struct Edge : IEquatable<Edge>
    {
        public readonly Vertex V1;
        public readonly Vertex V2;

        public Edge(Vertex a, Vertex b)
        {
            if (a.GetHashCode() < b.GetHashCode()) { V1 = a; V2 = b; }
            else { V1 = b; V2 = a; }
        }

        public bool Equals(Edge other) => V1 == other.V1 && V2 == other.V2;
        
        public override int GetHashCode() => HashCode.Combine(V1, V2);
    }
}
