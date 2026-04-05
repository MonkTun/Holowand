using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Mesh slicing utility adapted from UnityLightsaber (https://github.com/Tvtig/UnityLightsaber).
/// Cuts a mesh along a plane, producing two new GameObjects with proper meshes and colliders.
/// </summary>
public static class MeshSlicer
{
    /// <summary>
    /// Slice a GameObject along the given plane. Returns (positive side, negative side).
    /// The original GameObject is destroyed.
    /// </summary>
    public static (GameObject positive, GameObject negative) Slice(GameObject target, Plane plane, Material crossSectionMat = null)
    {
        MeshFilter mf = target.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            Debug.LogWarning("[MeshSlicer] Target has no MeshFilter or mesh.");
            return (null, null);
        }

        Mesh mesh = mf.sharedMesh;
        var sliceData = new SliceData(mesh, plane, target.transform);
        sliceData.Compute();

        if (sliceData.PositiveTriCount == 0 || sliceData.NegativeTriCount == 0)
        {
            Debug.LogWarning("[MeshSlicer] Plane does not intersect mesh.");
            return (null, null);
        }

        // Fill cross-section
        if (crossSectionMat == null)
        {
            var renderer = target.GetComponent<MeshRenderer>();
            crossSectionMat = renderer != null && renderer.sharedMaterials.Length > 0
                ? renderer.sharedMaterials[0]
                : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        }
        sliceData.FillCrossSection();

        // Build the two new GameObjects
        GameObject posGo = BuildHalf(sliceData.PositiveVerts, sliceData.PositiveNormals,
            sliceData.PositiveUVs, sliceData.PositiveTris, sliceData.CrossTrisPositive,
            target, crossSectionMat, "_pos");

        GameObject negGo = BuildHalf(sliceData.NegativeVerts, sliceData.NegativeNormals,
            sliceData.NegativeUVs, sliceData.NegativeTris, sliceData.CrossTrisNegative,
            target, crossSectionMat, "_neg");

        Object.Destroy(target);
        return (posGo, negGo);
    }

    private static GameObject BuildHalf(
        List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs,
        List<int> tris, List<int> crossTris,
        GameObject original, Material crossMat, string suffix)
    {
        Mesh mesh = new Mesh();
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);

        // Submesh 0: original triangles, Submesh 1: cross-section fill
        mesh.subMeshCount = crossTris.Count > 0 ? 2 : 1;
        mesh.SetTriangles(tris, 0);
        if (crossTris.Count > 0)
            mesh.SetTriangles(crossTris, 1);

        mesh.RecalculateBounds();

        GameObject go = new GameObject(original.name + suffix);
        go.transform.position = original.transform.position;
        go.transform.rotation = original.transform.rotation;
        go.transform.localScale = original.transform.localScale;

        go.AddComponent<MeshFilter>().mesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();

        // Copy original materials + cross-section material
        var origRenderer = original.GetComponent<MeshRenderer>();
        Material origMat = origRenderer != null && origRenderer.sharedMaterials.Length > 0
            ? origRenderer.sharedMaterials[0]
            : crossMat;

        if (crossTris.Count > 0)
            renderer.materials = new Material[] { origMat, crossMat };
        else
            renderer.materials = new Material[] { origMat };

        // Add convex mesh collider for physics
        var collider = go.AddComponent<MeshCollider>();
        collider.sharedMesh = mesh;
        collider.convex = true;

        return go;
    }

    // ---------------------------------------------------------------
    // Internal: mesh slicing computation
    // ---------------------------------------------------------------

    private class SliceData
    {
        private Mesh _mesh;
        private Plane _plane;
        private Transform _transform;

        public List<Vector3> PositiveVerts = new List<Vector3>();
        public List<Vector3> PositiveNormals = new List<Vector3>();
        public List<Vector2> PositiveUVs = new List<Vector2>();
        public List<int> PositiveTris = new List<int>();

        public List<Vector3> NegativeVerts = new List<Vector3>();
        public List<Vector3> NegativeNormals = new List<Vector3>();
        public List<Vector2> NegativeUVs = new List<Vector2>();
        public List<int> NegativeTris = new List<int>();

        public List<int> CrossTrisPositive = new List<int>();
        public List<int> CrossTrisNegative = new List<int>();

        private List<Vector3> _intersectionPoints = new List<Vector3>();

        public int PositiveTriCount => PositiveTris.Count / 3;
        public int NegativeTriCount => NegativeTris.Count / 3;

        public SliceData(Mesh mesh, Plane plane, Transform transform)
        {
            _mesh = mesh;
            _plane = plane;
            _transform = transform;
        }

        public void Compute()
        {
            Vector3[] verts = _mesh.vertices;
            Vector3[] normals = _mesh.normals;
            Vector2[] uvs = _mesh.uv;
            int[] tris = _mesh.triangles;

            // Ensure normals/uvs arrays exist
            if (normals == null || normals.Length != verts.Length)
            {
                _mesh.RecalculateNormals();
                normals = _mesh.normals;
            }
            if (uvs == null || uvs.Length != verts.Length)
                uvs = new Vector2[verts.Length];

            // Transform plane to local space
            Vector3 localPlaneNormal = _transform.InverseTransformDirection(_plane.normal);
            Vector3 localPlanePoint = _transform.InverseTransformPoint(_plane.normal * -_plane.distance);
            Plane localPlane = new Plane(localPlaneNormal, localPlanePoint);

            for (int i = 0; i < tris.Length; i += 3)
            {
                int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];

                Vector3 v0 = verts[i0], v1 = verts[i1], v2 = verts[i2];
                Vector3 n0 = normals[i0], n1 = normals[i1], n2 = normals[i2];
                Vector2 u0 = uvs[i0], u1 = uvs[i1], u2 = uvs[i2];

                bool s0 = localPlane.GetSide(v0);
                bool s1 = localPlane.GetSide(v1);
                bool s2 = localPlane.GetSide(v2);

                if (s0 == s1 && s1 == s2)
                {
                    // All on same side
                    AddTriangle(s0, v0, v1, v2, n0, n1, n2, u0, u1, u2);
                }
                else
                {
                    // Triangle crosses plane — split it
                    SplitTriangle(localPlane, v0, v1, v2, n0, n1, n2, u0, u1, u2, s0, s1, s2);
                }
            }
        }

        private void SplitTriangle(Plane plane,
            Vector3 v0, Vector3 v1, Vector3 v2,
            Vector3 n0, Vector3 n1, Vector3 n2,
            Vector2 u0, Vector2 u1, Vector2 u2,
            bool s0, bool s1, bool s2)
        {
            // Find the lone vertex (the one on the opposite side from the other two)
            Vector3 loneV, pairAV, pairBV;
            Vector3 loneN, pairAN, pairBN;
            Vector2 loneU, pairAU, pairBU;
            bool loneSide;

            if (s0 != s1 && s0 != s2)
            {
                loneV = v0; pairAV = v1; pairBV = v2;
                loneN = n0; pairAN = n1; pairBN = n2;
                loneU = u0; pairAU = u1; pairBU = u2;
                loneSide = s0;
            }
            else if (s1 != s0 && s1 != s2)
            {
                loneV = v1; pairAV = v0; pairBV = v2;
                loneN = n1; pairAN = n0; pairBN = n2;
                loneU = u1; pairAU = u0; pairBU = u2;
                loneSide = s1;
            }
            else
            {
                loneV = v2; pairAV = v0; pairBV = v1;
                loneN = n2; pairAN = n0; pairBN = n1;
                loneU = u2; pairAU = u0; pairBU = u1;
                loneSide = s2;
            }

            // Intersect edges: lone→pairA and lone→pairB
            Intersect(plane, loneV, pairAV, loneN, pairAN, loneU, pairAU,
                out Vector3 intA, out Vector3 intNA, out Vector2 intUA);
            Intersect(plane, loneV, pairBV, loneN, pairBN, loneU, pairBU,
                out Vector3 intB, out Vector3 intNB, out Vector2 intUB);

            _intersectionPoints.Add(intA);
            _intersectionPoints.Add(intB);

            // Lone side gets 1 triangle
            AddTriangle(loneSide, loneV, intA, intB, loneN, intNA, intNB, loneU, intUA, intUB);

            // Pair side gets 2 triangles (quad)
            AddTriangle(!loneSide, pairAV, intB, intA, pairAN, intNB, intNA, pairAU, intUB, intUA);
            AddTriangle(!loneSide, pairAV, pairBV, intB, pairAN, pairBN, intNB, pairAU, pairBU, intUB);
        }

        private void Intersect(Plane plane, Vector3 a, Vector3 b, Vector3 na, Vector3 nb,
            Vector2 ua, Vector2 ub, out Vector3 point, out Vector3 normal, out Vector2 uv)
        {
            Ray ray = new Ray(a, (b - a).normalized);
            plane.Raycast(ray, out float dist);
            float t = dist / (b - a).magnitude;
            t = Mathf.Clamp01(t);

            point = Vector3.Lerp(a, b, t);
            normal = Vector3.Lerp(na, nb, t).normalized;
            uv = Vector2.Lerp(ua, ub, t);
        }

        private void AddTriangle(bool positiveSide,
            Vector3 v0, Vector3 v1, Vector3 v2,
            Vector3 n0, Vector3 n1, Vector3 n2,
            Vector2 u0, Vector2 u1, Vector2 u2)
        {
            var verts = positiveSide ? PositiveVerts : NegativeVerts;
            var norms = positiveSide ? PositiveNormals : NegativeNormals;
            var uvList = positiveSide ? PositiveUVs : NegativeUVs;
            var triList = positiveSide ? PositiveTris : NegativeTris;

            int baseIdx = verts.Count;
            verts.Add(v0); verts.Add(v1); verts.Add(v2);
            norms.Add(n0); norms.Add(n1); norms.Add(n2);
            uvList.Add(u0); uvList.Add(u1); uvList.Add(u2);
            triList.Add(baseIdx); triList.Add(baseIdx + 1); triList.Add(baseIdx + 2);
        }

        /// <summary>
        /// Fill the cross-section hole with triangles using a fan from the centroid.
        /// </summary>
        public void FillCrossSection()
        {
            if (_intersectionPoints.Count < 3) return;

            // Compute centroid of intersection points
            Vector3 centroid = Vector3.zero;
            foreach (var p in _intersectionPoints)
                centroid += p;
            centroid /= _intersectionPoints.Count;

            // Transform plane normal to local space for face normal
            Vector3 localNormal = _transform.InverseTransformDirection(_plane.normal).normalized;

            // Sort intersection points by angle around centroid
            Vector3 up = Vector3.Cross(localNormal, _intersectionPoints[0] - centroid).normalized;
            if (up.sqrMagnitude < 0.001f)
                up = Vector3.Cross(localNormal, Vector3.up).normalized;
            if (up.sqrMagnitude < 0.001f)
                up = Vector3.Cross(localNormal, Vector3.right).normalized;

            _intersectionPoints.Sort((a, b) =>
            {
                Vector3 da = a - centroid, db = b - centroid;
                float angleA = Mathf.Atan2(Vector3.Dot(da, up), Vector3.Dot(da, Vector3.Cross(localNormal, up)));
                float angleB = Mathf.Atan2(Vector3.Dot(db, up), Vector3.Dot(db, Vector3.Cross(localNormal, up)));
                return angleA.CompareTo(angleB);
            });

            // Remove near-duplicate points
            var cleaned = new List<Vector3> { _intersectionPoints[0] };
            for (int i = 1; i < _intersectionPoints.Count; i++)
            {
                if (Vector3.Distance(_intersectionPoints[i], cleaned[cleaned.Count - 1]) > 0.001f)
                    cleaned.Add(_intersectionPoints[i]);
            }

            if (cleaned.Count < 3) return;

            // Fan triangulation from centroid — add to both sides with opposing normals
            for (int i = 0; i < cleaned.Count; i++)
            {
                int next = (i + 1) % cleaned.Count;

                // Positive side
                int basePos = PositiveVerts.Count;
                PositiveVerts.Add(centroid);
                PositiveVerts.Add(cleaned[i]);
                PositiveVerts.Add(cleaned[next]);
                PositiveNormals.Add(localNormal);
                PositiveNormals.Add(localNormal);
                PositiveNormals.Add(localNormal);
                PositiveUVs.Add(Vector2.zero);
                PositiveUVs.Add(Vector2.zero);
                PositiveUVs.Add(Vector2.zero);
                CrossTrisPositive.Add(basePos);
                CrossTrisPositive.Add(basePos + 1);
                CrossTrisPositive.Add(basePos + 2);

                // Negative side (reversed winding)
                int baseNeg = NegativeVerts.Count;
                NegativeVerts.Add(centroid);
                NegativeVerts.Add(cleaned[next]);
                NegativeVerts.Add(cleaned[i]);
                NegativeNormals.Add(-localNormal);
                NegativeNormals.Add(-localNormal);
                NegativeNormals.Add(-localNormal);
                NegativeUVs.Add(Vector2.zero);
                NegativeUVs.Add(Vector2.zero);
                NegativeUVs.Add(Vector2.zero);
                CrossTrisNegative.Add(baseNeg);
                CrossTrisNegative.Add(baseNeg + 1);
                CrossTrisNegative.Add(baseNeg + 2);
            }
        }
    }
}
