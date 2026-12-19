using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace ForestCamp
{
    /// <summary>
    /// A body of water the player can swim in: a trigger box whose top face is the water surface.
    /// The player asks <see cref="TryGetSurface"/> each frame instead of relying on trigger events,
    /// so starting a round already in the water works too.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    [AutoStaticsCleanup]
    public partial class WaterVolume : MonoBehaviour
    {
        static readonly List<WaterVolume> Active = new();

        BoxCollider box;

        void Awake()
        {
            box = GetComponent<BoxCollider>();
            box.isTrigger = true;
        }

        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);

        /// <summary>True if the point is inside any water; returns that water's surface height.</summary>
        public static bool TryGetSurface(Vector3 point, out float surfaceY)
        {
            foreach (var w in Active)
            {
                Bounds b = w.box.bounds;
                if (point.x > b.min.x && point.x < b.max.x && point.z > b.min.z && point.z < b.max.z &&
                    point.y > b.min.y && point.y < b.max.y)
                {
                    surfaceY = b.max.y;
                    return true;
                }
            }
            surfaceY = 0f;
            return false;
        }
    }
}
