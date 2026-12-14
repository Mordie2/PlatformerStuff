using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace TreeClimb.Editor
{
    static class BarkVerification
    {
        const string Profiles = "Assets/Prototypes/TreeClimb/Configuration/Environment/";
        const string Folder = "Logs/Bark/";
        static readonly float[] Heights = { -20, 0, 40, 240, 400, 500, 600, 1000, 2000, 50000 };

        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        [MenuItem("Tree Climb/Verification/Environment/Verify Bark and Capture", false, 411)]
        public static void Run()
        {
            var source = Object.FindFirstObjectByType<ClimbEnvironment>();
            Check(source && !Application.isPlaying, "Open TreeClimb in Edit Mode.");
            Directory.CreateDirectory(Folder);
            var report = new StringBuilder();
            var preview = new PreviewRenderUtility();
            var root = new GameObject("Bark verification") { hideFlags = HideFlags.HideAndDontSave };
            preview.AddSingleGO(root);
            var tree = root.AddComponent<ClimbEnvironment>();
            var camera = preview.camera;
            camera.cullingMask = ~0;
            camera.nearClipPlane = .01f;
            camera.farClipPlane = 100;
            camera.orthographic = true;
            camera.orthographicSize = 9.78f;
            camera.aspect = 9f / 16;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            tree.viewCamera = camera;
            tree.trunk = source.trunk;
            tree.sceneryShader = source.sceneryShader;
            try
            {
                foreach (string name in new[] { "Test", "Bark Variation Demo", "Organic Bark Demo", "Height-Based Bark Demo" })
                {
                    var original = AssetDatabase.LoadAssetAtPath<SceneryProfile>(Profiles + name + ".asset");
                    Check(original, "Missing " + name);
                    var profile = Object.Instantiate(original);
                    try
                    {
                        tree.sceneryProfile = profile;
                        var b = profile.barkVariation;
                        if (name != "Test")
                        {
                            Check(b.HasTiles && b.tiles.Length == 6 && b.overlays.Length == 8, "Missing artwork");
                            long bytes = 0;
                            foreach (var t in b.tiles)
                            {
                                Check(t.Valid, t.displayName);
                                if (t.texture != profile.barkTexture) bytes += Profiler.GetRuntimeMemorySizeLong(t.texture);
                            }
                            foreach (var d in b.overlays)
                            {
                                Check(d.Valid, d.displayName);
                                bytes += Profiler.GetRuntimeMemorySizeLong(d.texture);
                            }
                            report.AppendLine($"Imported additional textures: {bytes} bytes");
                        }
                        else Check(!b.HasTiles && !b.details && !b.heightVariation, "Legacy profile changed");

                        int peak = 0;
                        var materials = new HashSet<Material>();
                        foreach (float y in Heights)
                        {
                            Move(tree, y);
                            peak = Mathf.Max(peak, tree.ActiveBarkDetails);
                            int visible = 0;
                            foreach (var r in tree.GetComponentsInChildren<MeshRenderer>())
                            {
                                materials.Add(r.sharedMaterial);
                                if (r.enabled && r.bounds.max.y >= y - 9.78f && r.bounds.min.y <= y + 9.78f) visible++;
                            }
                            report.AppendLine($"{name} at {y}: {visible} visible meshes incl. forest, {tree.ActiveBarkDetails} details");
                            if (y == 0 || name == "Height-Based Bark Demo" && y > 0) Capture(preview, name + y);
                        }
                        Check(peak <= b.maxVisible && (b.details ? peak > 0 : peak == 0), "Detail budget");
                        Check(materials.Count <= 3, "Unexpected material instances");
                        report.AppendLine($"Shared materials: {materials.Count}");
                        if (name != "Height-Based Bark Demo") continue;
                        Move(tree, 0);
                        Capture(preview, "Revisit");
                        Check(File.ReadAllBytes(Folder + name + "0.png").SequenceEqual(
                            File.ReadAllBytes(Folder + "Revisit.png")), "Revisit changed rendered pixels");
                        VerifyPlacement(tree, b);
                        tree.previewQuality = 0;
                        tree.InvalidateScenery();
                        Move(tree, 0);
                        Check(tree.ActiveBarkDetails == 0, "Low quality details");
                        Capture(preview, "Low");
                        tree.previewQuality = 1;
                        b.minimumSpacing = .5f;
                        b.density = 1;
                        tree.InvalidateScenery();
                        Move(tree, 100);
                        Check(tree.ActiveBarkDetails <= 8, "Medium budget");
                        tree.previewQuality = 2;
                        b.length = 2;
                        b.blendDistance = 1.5f;
                        tree.InvalidateScenery();
                        Move(tree, 20);
                        Capture(preview, "Dense");
                        b.density = .08f;
                        tree.InvalidateScenery();
                        Move(tree, 20);
                        Capture(preview, "Sparse");
                        b.details = b.heightVariation = false;
                        b.colourVariation = b.offsetRandomness = b.repeatRandomness = 0;
                        foreach (var t in b.tiles)
                        {
                            b.tiles = new[] { t };
                            tree.InvalidateScenery();
                            Move(tree, 0);
                            Capture(preview, t.displayName);
                        }
                        profile.barkMode = SceneryTextureMode.FullColor;
                        tree.InvalidateScenery();
                        Move(tree, 0);
                        Capture(preview, "FullColour");
                    }
                    finally { Object.DestroyImmediate(profile); }
                }
                Check(!ShaderUtil.ShaderHasError(tree.sceneryShader), "Tree scenery shader errors");
                report.AppendLine("PASS");
                Debug.Log("Bark verification passed. See Logs/Bark.");
            }
            catch (Exception e) { report.AppendLine("FAIL " + e); throw; }
            finally
            {
                File.WriteAllText(Folder + "Checks.txt", report.ToString());
                tree.enabled = false;
                preview.Cleanup();
            }
        }

        static void VerifyPlacement(ClimbEnvironment tree, BarkVariation b)
        {
            var rng = UnityEngine.Random.state;
            var trunk = tree.trunk;
            float step = trunk.RowHeight;
            foreach (int seed in new[] { 431, 0, -71089 })
            {
                b.seed = seed;
                b.detailSeed = ~seed;
                var samples = new Dictionary<float, string>();
                string Signature(float y)
                {
                    int n = b.Band(y, step);
                    float start = b.StartRow(n, step) * step;
                    Check(start <= y && y < b.StartRow(n+1, step) * step, "Band lookup");
                    var tile = b.Evaluate(n, step);
                    string s = $"{tile.tile.displayName}/{tile.uv}/{(y-start)/b.BlendLength(n,step):R}/{b.Region(y).Tint}";
                    for (int j = -6; j <= 6; j++)
                    {
                        if (!b.Place(Mathf.FloorToInt(y / b.Pitch) + j, trunk, out var p)) continue;
                        s += $"/{p.art.displayName}/{p.position.x:R}/{p.position.y:R}/{p.angle:R}/{p.size}/{p.colour}";
                        float a = p.angle * Mathf.Deg2Rad;
                        float rx = .5f * (Mathf.Abs(Mathf.Cos(a)) * p.size.x + Mathf.Abs(Mathf.Sin(a)) * p.size.y);
                        for (int r = -8; r <= 8; r++)
                        {
                            var e = trunk.Edges(p.position.y + p.radiusY * r / 8);
                            Check(e.x <= p.position.x - rx && e.y >= p.position.x + rx, "Off-trunk detail");
                        }
                    }
                    return s;
                }
                foreach (float y in Heights) samples.Add(y, Signature(y));
                for (int i = Heights.Length - 1; i >= 0; i--)
                    Check(samples[Heights[i]] == Signature(Heights[i]), "Reverse lookup");
                var order = new System.Random(seed);
                for (int i = 0; i < 80; i++)
                {
                    float y = Heights[order.Next(Heights.Length)];
                    Check(samples[y] == Signature(y), "Random access");
                }
            }
            Check(UnityEngine.Random.state.Equals(rng), "Gameplay random state changed");
            var test = new BarkVariation { enabled = true, preventImmediateRepeats = false };
            Check(test.Evaluate(0, step).tile == null, "Empty fallback");
            test.tiles = new[] { new BarkTile(), new BarkTile { texture = b.tiles[0].texture, weight = 0 },
                new BarkTile { enabled = false, texture = b.tiles[1].texture }, null };
            Check(!test.HasTiles && test.Evaluate(50, step).tile == null, "Invalid fallback");
            test.tiles[1].weight = 1;
            Check(test.Evaluate(11, step).tile == test.tiles[1], "Single valid tile");
            test.tiles[2].enabled = true;
            test.tiles[2].weight = 3;
            int rare = 0;
            for (int i = 0; i < 10000; i++) if (test.Evaluate(i, step).tile == test.tiles[1]) rare++;
            Check(rare > 2300 && rare < 2700, "Weighted distribution " + rare);
            test.heightVariation = true;
            test.regions = new[] { new BarkRegion { startHeight = 10, grain = 2, transition = 10 },
                new BarkRegion { startHeight = -10, grain = 0, transition = 100 } };
            Check(test.Region(10).Grain == 0 && test.Region(15).Grain == 1 && test.Region(50).Grain == 2,
                "Unsorted overlapping region blend");
        }

        static void Move(ClimbEnvironment tree, float y)
        {
            tree.viewCamera.transform.position = new Vector3(0, y, -10);
            tree.Refresh();
        }

        static void Capture(PreviewRenderUtility preview, string name)
        {
            preview.BeginStaticPreview(new Rect(0, 0, 360, 640));
            Texture2D image;
            try { preview.Render(true, false); }
            finally { image = preview.EndStaticPreview(); }
            try
            {
                Check(image.GetPixel(180, 320) != image.GetPixel(10, 320), "Blank capture " + name);
                File.WriteAllBytes(Folder + name + ".png", image.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(image); }
        }
    }
}
