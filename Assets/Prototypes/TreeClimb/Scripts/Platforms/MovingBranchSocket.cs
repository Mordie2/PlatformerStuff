using UnityEngine;

namespace TreeClimb
{
    // A short wooden socket bridges an outward sweep. Only this decoration changes length.
    public class MovingBranchSocket : MonoBehaviour
    {
        ClimbEnvironment environment;
        SpriteRenderer art;
        Vector2 rootOffset;
        LineRenderer wood;

        public static Vector3 ArtRoot(SpriteRenderer visual, Vector2 offset)
        {
            if (visual.flipX) offset.x = -offset.x;
            return visual.transform.TransformPoint(offset);
        }

        public void Initialize(ClimbEnvironment tree, SpriteRenderer visual, Vector2 offset)
        {
            environment = tree;
            art = visual;
            rootOffset = offset;
            wood = gameObject.AddComponent<LineRenderer>();
            wood.sharedMaterial = art.sharedMaterial;
            wood.sortingOrder = art.sortingOrder - 1;
            wood.useWorldSpace = true;
            wood.positionCount = 3;
            wood.startWidth = 0.12f;
            wood.endWidth = 0.045f;
            wood.startColor = tree.barkLight;
            wood.endColor = tree.barkShadow;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (wood == null) return;
            Vector3 end = ArtRoot(art, rootOffset);
            var edges = environment.trunk.Edges(end.y);
            float startX = Mathf.Clamp(end.x, edges.x + 0.09f, edges.y - 0.09f);
            float dx = end.x - startX;
            wood.enabled = Mathf.Abs(dx) > 0.015f;
            if (!wood.enabled) return;
            wood.SetPosition(0, new Vector3(startX, end.y - Mathf.Abs(dx)*0.14f, end.z));
            wood.SetPosition(1, new Vector3(startX + dx*0.52f, end.y - 0.025f, end.z));
            wood.SetPosition(2, end);
        }
    }
}
