using System;
using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Shared detailed and inexpensive full-height canopy meshes for the same planted trees.</summary>
    [CreateAssetMenu(menuName="Voxel Racer/Forest LOD Palette",fileName="ForestPalette")]
    public sealed class VoxelForestPalette : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public GameObject prefab;
            public Mesh detailedMesh, canopyMesh;
            public Material material;
            [Tooltip("Relative regional preferences: X = coast, Y = jungle, Z = banana grove, W = rocky edge.")]
            public Vector4 regionWeights = Vector4.one;
            [Tooltip("Uses the separate middle-layer population, setback and draw-distance controls.")]
            public bool middleLayer;
        }
        public Entry[] entries=Array.Empty<Entry>();
    }
}
