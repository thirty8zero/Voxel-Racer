using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Owned reusable native mesh; preview clones never release the source's mesh.</summary>
    public sealed class VoxelLandscapeMesh : MonoBehaviour
    {
        [SerializeField, HideInInspector] private Mesh mesh;
        [SerializeField, HideInInspector] private int meshOwner;
        private readonly List<Color32> colours = new();
        public Mesh Mesh => mesh;
        internal void UpdateMesh(List<Vector3> vertices, List<Vector2> uv, List<int> triangles)
        {
            if (mesh == null || meshOwner != GetInstanceID())
            {
                mesh = new Mesh { name = gameObject.name + " Mesh", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic(); meshOwner = GetInstanceID();
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            colours.Clear(); for (int i=0;i<vertices.Count;i++) colours.Add(new Color32(255,255,255,255));
            mesh.SetColors(colours);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); GetComponent<MeshFilter>().sharedMesh = mesh;
        }
        private void OnDestroy()
        {
            if (mesh == null || meshOwner != GetInstanceID()) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }
    }
}
