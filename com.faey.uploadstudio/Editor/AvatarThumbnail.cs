using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static Faey.Uploads.L10n;

namespace Faey.Uploads
{
    [Serializable]
    internal struct Framing
    {
        // Zero-initialized rows, including queues saved before framing, use the original view.
        [SerializeField] float zoomOffset;
        public float Zoom
        {
            get => 1 + zoomOffset;
            set => zoomOffset = Mathf.Clamp(value,.5f,8f) - 1;
        }
        public const float PanLimit = 1.5f;
        public float x, y, yaw, pitch;

        public void Drag(Vector2 delta, float height, bool rotate)
        {
            if (rotate)
            {
                yaw = Mathf.Repeat(yaw + delta.x + 180,360) - 180;
                pitch = Mathf.Clamp(pitch + delta.y,-90,90);
                return;
            }
            float scale = 2 / (height * Zoom);
            x = Mathf.Clamp(x + delta.x * scale,-PanLimit,PanLimit);
            y = Mathf.Clamp(y - delta.y * scale,-PanLimit,PanLimit);
        }
    }

    internal sealed class AvatarThumbnail : IDisposable
    {
        const int Width = 800, Height = 600;
        const float Aspect = (float)Width / Height;
        public readonly string FileName;
        readonly bool temporary;

        public static string OverridePath(string guid)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid ?? "");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext is ".png" or ".jpg" or ".jpeg" ? Path.GetFullPath(path) : null;
        }

        // Check the source bytes, not just the imported texture or its extension.
        internal static bool ValidImage(string path)
        {
            if (path == null) return false;
            Texture2D test = null;
            try
            {
                var bytes = File.ReadAllBytes(path);
                if (bytes.Length < 8 || !((bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71) ||
                    (bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255))) return false;
                test = new Texture2D(2,2);
                return test.LoadImage(bytes,true);
            }
            catch (Exception) { return false; }
            finally { if (test) Object.DestroyImmediate(test); }
        }

        public static AvatarThumbnail Prepare(Row row,Color? background,ThumbnailMode mode) =>
            mode == ThumbnailMode.Keep ? null : new AvatarThumbnail(row,background,mode);

        internal AvatarThumbnail(Row row, Color? background) : this(row,background,row.Mode("")) { }

        AvatarThumbnail(Row row, Color? background,ThumbnailMode mode)
        {
            if (mode == ThumbnailMode.Custom)
            {
                FileName = OverridePath(row.image);
                if (!ValidImage(FileName)) throw new InvalidOperationException(T("image"));
                return;
            }

            var texture = Render(row.source,background,row.framing);
            try
            {
                FileName = Path.Combine(Application.temporaryCachePath,"FaeyUpload-" + Guid.NewGuid().ToString("N") + ".png");
                temporary = true;
                File.WriteAllBytes(FileName,texture.EncodeToPNG());
            }
            catch { Dispose(); throw; }
            finally { Object.DestroyImmediate(texture); }
        }

        public void Dispose()
        {
            if (!temporary) return;
            try { File.Delete(FileName); }
            catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        // Keep the copy inactive. Submit its visible meshes explicitly so cameras, lights,
        // scripts and unrelated scene objects cannot participate in the portrait.
        public static Texture2D Render(GameObject source, Color? background, Framing framing = default)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException(T("capture.graphics"));
            // Read the editor environment before switching to the isolated preview scene.
            var view = SceneView.lastActiveSceneView;
            var sky = !background.HasValue && (!view || view.sceneViewState.skyboxEnabled)
                ? RenderSettings.skybox : null;
            var clearColor = background ?? (view && view.camera ? view.camera.backgroundColor : Color.gray);
            var preview = new PreviewRenderUtility();
            var baked = new List<Mesh>();
            var previous = RenderTexture.active;
            bool asyncShaders = ShaderUtil.allowAsyncCompilation;
            try
            {
                var holder = new GameObject("Faey Upload Preview") { hideFlags = HideFlags.HideAndDontSave };
                holder.SetActive(false);
                preview.AddSingleGO(holder);
                var copy = Object.Instantiate(source,holder.transform,false);
                copy.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                var camera = preview.camera;
                Bounds bounds = default;
                bool found = false;
                foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true))
                {
                    if (!Visible(renderer,copy.transform)) continue;
                    Mesh mesh;
                    if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
                    {
                        mesh = new Mesh();
                        baked.Add(mesh);
                        skin.BakeMesh(mesh);
                        mesh.RecalculateBounds();
                    }
                    else if (renderer is MeshRenderer && renderer.TryGetComponent<MeshFilter>(out var filter))
                        mesh = filter.sharedMesh;
                    else continue;
                    if (!mesh || mesh.vertexCount == 0 || mesh.subMeshCount == 0) continue;
                    var materials = renderer.sharedMaterials;
                    var matrix = renderer.transform.localToWorldMatrix;
                    bool drawn = false;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (!materials[i]) continue;
                        Graphics.DrawMesh(mesh,matrix,materials[i],0,camera,Math.Min(i,mesh.subMeshCount-1),
                            null,ShadowCastingMode.Off,false,null,false);
                        drawn = true;
                    }
                    if (!drawn) continue;
                    var b = mesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var point = matrix.MultiplyPoint3x4(new Vector3((i&1)==0 ? b.min.x : b.max.x,
                            (i&2)==0 ? b.min.y : b.max.y,(i&4)==0 ? b.min.z : b.max.z));
                        if (!found) bounds = new Bounds(point,Vector3.zero);
                        else bounds.Encapsulate(point);
                        found = true;
                    }
                }

                float halfHeight = Mathf.Max(bounds.extents.y,bounds.extents.x / Aspect) * 1.12f;
                if (!found || !(halfHeight > 0) || float.IsInfinity(halfHeight))
                    throw new InvalidOperationException(T("capture.empty"));
                camera.orthographic = true;
                camera.orthographicSize = halfHeight / framing.Zoom;
                camera.aspect = Aspect;
                camera.nearClipPlane = .01f;
                // Enclose the full mesh at any orbit angle. Pan in the camera plane.
                float distance = bounds.extents.magnitude + 1;
                camera.farClipPlane = 2 * distance;
                var rotation = Quaternion.Euler(framing.pitch,180 + framing.yaw,0);
                var offset = new Vector3(-framing.x * halfHeight,-framing.y * halfHeight,-distance);
                camera.transform.SetPositionAndRotation(bounds.center + rotation * offset,rotation);
                camera.backgroundColor = clearColor;
                camera.clearFlags = sky ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                if (sky) camera.gameObject.AddComponent<Skybox>().material = sky;
                preview.ambientColor = new Color(.4f,.4f,.4f);
                preview.lights[0].transform.rotation = Quaternion.Euler(32,150,0);
                preview.lights[0].intensity = .75f;
                preview.lights[1].transform.rotation = Quaternion.Euler(15,220,0);
                preview.lights[1].intensity = .25f;
                ShaderUtil.allowAsyncCompilation = false;
                preview.BeginStaticPreview(new Rect(0,0,Width,Height));
                Texture2D result = null;
                try { preview.Render(false,false); }
                finally { result = preview.EndStaticPreview(); }
                return result;
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = asyncShaders;
                RenderTexture.active = previous;
                preview.Cleanup();
                foreach (var mesh in baked) Object.DestroyImmediate(mesh);
            }
        }

        static bool Visible(Renderer renderer, Transform root)
        {
            if (!renderer.enabled || renderer.forceRenderingOff || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
                return false;
            for (var t = renderer.transform; t != root; t = t.parent)
                if (!t.gameObject.activeSelf || t.CompareTag("EditorOnly")) return false;
            return true;
        }
    }
}
