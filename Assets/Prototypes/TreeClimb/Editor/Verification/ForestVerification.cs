using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TreeClimb.Editor
{
    [InitializeOnLoad]
    static class ForestVerification
    {
        const string Folder = "Logs/TreeClimbForest/";
        const string Key = "TreeClimb.ForestReview";
        static IEnumerator routine;
        static ForestVerification()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) EditorApplication.update -= Tick;
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.EraseBool(Key);
                routine = Review();
                EditorApplication.update += Tick;
            };
        }
        [MenuItem("Tree Climb/Verification/Environment/Verify Forest and Capture", false, 410)]
        static void Run()
        {
            if (EditorApplication.isPlaying) return;
            PrototypeSetup.CreateOrOpen();
            SessionState.SetBool(Key,true);
            EditorApplication.isPlaying = true;
        }
        static void Tick()
        {
            try { if (routine.MoveNext()) return; }
            catch (Exception e) { File.AppendAllText(Folder+"Results.txt","FAIL "+e+"\n"); Debug.LogException(e); }
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
        static void Require(bool pass,string message)
        {
            if (!pass) throw new Exception(message);
        }
        static IEnumerator Review()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Folder+"Results.txt","Portrait forest Play Mode review\n");
            var manager = Object.FindFirstObjectByType<GameManager>();
            manager.deathCinematic.enabled = false;
            var g = manager.platformGenerator;
            var tree = g.environment;
            var camera = manager.viewCamera;
            var p = manager.player;
            var canvas = manager.playingPanel.GetComponentInParent<Canvas>(true).rootCanvas;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            var controller = camera.GetComponent<CameraController>();
            controller.enabled = false;
            p.windStrength = 0;
            g.movingPlatformMinimumScore = g.breakablePlatformMinimumScore = 0;
            int[] seeds = {41, 97, 313};
            int total = 0, peak = 0, directions = 0;
            foreach (int seed in seeds)
            {
                tree.trunk.seed = g.seed = seed;
                manager.RestartRun();
                var seen = new HashSet<int>();
                int pool = 0;
                long meshBytes = 0;
                for (int step=0; step<=320; step++)
                {
                    float y=step*4;
                    p.ResetRun(new Vector2(0,y),true);
                    p.Body.simulated=false;
                    camera.transform.position = new Vector3(0,y+3,-10);
                    tree.Refresh();
                    g.SendMessage("Update");
                    if (pool==0)
                    {
                        pool=tree.ActiveSegmentCount;
                        meshBytes=MeshMemory(tree);
                    }
                    Require(tree.ActiveSegmentCount==pool,"Trunk pool grew at constant zoom");
                    peak=Mathf.Max(peak,g.Platforms.Count);
                    Require(g.Platforms.Count<50,"Live platform count grew beyond camera and cleanup range");
                    foreach (var b in g.Platforms)
                    {
                        if (!seen.Add(b.GetInstanceID())) continue;
                        var art=b.GetComponentInChildren<SpriteRenderer>();
                        var surface=b.GetComponent<BoxCollider2D>();
                        var mover=b.GetComponent<PlatformerMovingPlatform>();
                        var root=MovingBranchSocket.ArtRoot(art,mover!=null?g.movingRoot:g.branchRoot);
                        var edges=tree.trunk.Edges(root.y);
                        Require(root.x>=edges.x-.002f && root.x<=edges.y+.002f,"Detached spawn at "+root+" seed "+seed);
                        Require(Mathf.Abs(art.transform.position.y-b.TransformPoint(surface.offset+Vector2.up*surface.size.y*.5f).y)<.003f,"Landing pivot drift");
                        Require(Mathf.Abs(b.position.x)+surface.size.x*Mathf.Abs(b.lossyScale.x)*.5f <= p.horizontalLimit+.01f,"Branch crosses playable bounds");
                        if (b.name.Contains(" Branch ")) directions |= root.x < b.position.x ? 1 : 2;
                        if (mover!=null) Require(b.GetComponent<MovingBranchSocket>()!=null,"Missing moving socket");
                    }
                    int captureStep=seed==41?1:seed==97?22:55;
                    if (step==captureStep)
                    {
                        var landing=g.Platforms.Find(b=>b.position.y>=y && b.position.y<y+3 && b.GetComponent<PlatformerMovingPlatform>()==null);
                        if(landing==null) landing=g.Platforms[g.Platforms.Count/2];
                        var surface=landing.GetComponent<BoxCollider2D>();
                        float top=landing.TransformPoint(surface.offset+Vector2.up*surface.size.y*.5f).y;
                        float feet=p.GetComponent<BoxCollider2D>().size.y*Mathf.Abs(p.transform.lossyScale.y)*.5f;
                        p.ResetRun(new Vector2(landing.position.x,top+feet+.015f),true);
                        p.Body.linearVelocity=Vector2.up;
                        manager.SendMessage("Update");
                        p.Body.simulated=false;
                        Capture(camera,tree,Folder+"Forest-"+seed+"-"+(int)y+"m.png");
                    }
                    if(step%6==0) yield return null;
                }
                total+=seen.Count;
                Require(MeshMemory(tree)==meshBytes,"Retained scenery mesh memory grew during the climb");
                Require(g.TotalRemoved>500,"High-water cleanup did not run");
                camera.transform.position = new Vector3(0,40,-10);
                tree.Refresh();
                Require(tree.ActiveSegmentCount==pool,"Downward camera jump changed pool capacity");
                File.AppendAllText(Folder+"Results.txt",$"Seed {seed}: 1280 m, {seen.Count} branches, {pool} recycled trunk meshes, {meshBytes} bytes of retained scenery meshes.\n");
                manager.QuitRun();
                Require(g.Platforms.Count==0,"Quit retained live branches");
                yield return null;
            }
            Require(directions==3,"Missing branch orientation");
            File.AppendAllText(Folder+"Results.txt",$"PASS {total} branches across 3 seeds, peak {peak} live branches. Both orientations, collider pivots, root attachment, screen bounds, reverse traversal, replay and quit passed.\n");
        }
        static long MeshMemory(ClimbEnvironment tree)
        {
            long bytes=0;
            foreach (var filter in tree.GetComponentsInChildren<MeshFilter>())
                bytes+=UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(filter.sharedMesh);
            return bytes;
        }

        static void Capture(Camera camera,ClimbEnvironment tree,string path)
        {
            var target=RenderTexture.GetTemporary(720,1280,24);
            var active=RenderTexture.active;
            var previous=camera.targetTexture;
            var size=camera.orthographicSize;
            var aspect=camera.aspect;
            var image=new Texture2D(720,1280,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                camera.aspect=720f/1280f;
                camera.orthographicSize=5.5f/camera.aspect;
                tree.Refresh();
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,720,1280),0,0);
                image.Apply();
                int barkSamples = 0;
                for (int y = 180; y < 1100; y += 14)
                {
                    Color pixel = image.GetPixel(360,y);
                    if (pixel.r > pixel.g * 1.08f && pixel.g > pixel.b) barkSamples++;
                }
                Require(barkSamples > 25, "Central trunk is missing from the rendered portrait");
                File.WriteAllBytes(path,image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=previous;
                camera.aspect=aspect;
                camera.orthographicSize=size;
                RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
