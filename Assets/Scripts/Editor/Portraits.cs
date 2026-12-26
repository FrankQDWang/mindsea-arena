using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mindsea.Game.Editor
{
    /// <summary>
    /// Pictures of a pilot on the stage, in its light and with its lens settings, from near enough to judge a face:
    /// Unity -batchmode -projectPath . -executeMethod Mindsea.Game.Editor.Portraits.Run -out folder [-who HeHun] [-shapes blink,glare]
    /// </summary>
    public static class Portraits
    {
        public static void Run()
        {
            string folder = Film.Argument("-out", "Recordings"), who = Film.Argument("-who", "HeHun");
            Directory.CreateDirectory(folder);
            EditorSceneManager.OpenScene("Assets/Scenes/Arena.unity");
            Battle battle = Object.FindAnyObjectByType<Battle>();
            PilotView pilot = Object.Instantiate(battle.people.First(p => p.id == who).view);
            foreach (Transform other in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (other && (other.GetComponent<PilotView>() || other.GetComponent<WeaponView>() || other.GetComponent<VeinView>())) other.gameObject.SetActive(false);
            pilot.gameObject.SetActive(true);
            GameObject model = pilot.animator.gameObject;
            var skin = (SkinnedMeshRenderer)pilot.body;
            skin.meshLodSelectionBias = 0;                       // close enough to see every hair
            skin.forceMatrixRecalculationPerRender = true;       // many poses within one frame of the editor
            var block = new MaterialPropertyBlock();
            block.SetColor("_Rim", battle.rims[0] * pilot.light);
            for (int i = 0; i < skin.sharedMaterials.Length; i++) skin.SetPropertyBlock(block, i);
            AnimationClip idle = pilot.animator.runtimeAnimatorController.animationClips.First(c => c.name == "Idle");
            Camera camera = Camera.main;
            pilot.transform.position = new Vector3(0, 0.05f, 0);
            Vector3 sun = -RenderSettings.sun.transform.forward;
            float toSun = Mathf.Atan2(sun.x, sun.z) * Mathf.Rad2Deg;
            Transform head = model.GetComponentsInChildren<Transform>().First(t => t.name == "head");
            // As the drawing shows it: upright, straight on, under a white lamp from the upper left. Then the same on the stage.
            Light lamp = RenderSettings.sun;
            var (way, color, strength) = (lamp.transform.rotation, lamp.color, lamp.intensity);
            foreach (string light in new[] { "lamp", "stage" })
            {
                pilot.transform.rotation = Quaternion.Euler(0, toSun + (light == "lamp" ? 0 : 20), 0);
                Vector3 to = pilot.transform.forward, face = pilot.transform.position + Vector3.up * 1.7465f;
                if (light == "lamp") { lamp.transform.rotation = Quaternion.LookRotation(-to - Vector3.up * 0.7f + pilot.transform.right * -0.35f); lamp.color = Color.white; lamp.intensity = 2; }
                else { lamp.transform.rotation = way; lamp.color = color; lamp.intensity = strength; }
                camera.nearClipPlane = 0.05f;
                camera.transform.position = face + to * 1.85f;
                camera.transform.LookAt(face - Vector3.up * 0.02f);
                camera.fieldOfView = 11;
                Shoot(camera, Path.Combine(folder, $"{light}_front.png"));
                camera.transform.position = face - pilot.transform.right * 1.85f;
                camera.transform.LookAt(face - Vector3.up * 0.02f);
                Shoot(camera, Path.Combine(folder, $"{light}_side.png"));
                // From behind and above, as in a fight.
                camera.transform.position = pilot.transform.position - to * 4.2f + Vector3.up * 3.6f;
                camera.transform.LookAt(pilot.transform.position + Vector3.up);
                camera.fieldOfView = 34;
                Shoot(camera, Path.Combine(folder, $"{light}_behind.png"));
            }
            // The face turned halfway to the sun, away from it, and with the sun from the side.
            foreach (var (light, turned) in new[] { ("sun", 40f), ("side", 90f), ("back", 165f) })
            {
                pilot.transform.rotation = Quaternion.Euler(0, toSun + turned, 0);
                idle.SampleAnimation(model, 0.4f);
                Vector3 face = head.position + Vector3.up * 0.05f;
                foreach (var (view, angle, far, lens) in new[] { ("front", 0f, 1.3f, 20f), ("half", -40f, 1.3f, 20f), ("profile", -88f, 1.3f, 20f), ("bust", -18f, 2.2f, 30f), ("whole", -25f, 4.6f, 30f), ("fight", -10f, 9f, 58f) })
                {
                    Vector3 at = view == "whole" || view == "fight" ? pilot.transform.position + Vector3.up * 0.95f : view == "bust" ? face - Vector3.up * 0.16f : face;
                    camera.transform.position = at + Quaternion.Euler(0, angle, 0) * pilot.transform.forward * far + Vector3.up * (far * 0.03f);
                    camera.transform.LookAt(at);
                    camera.fieldOfView = lens;
                    camera.nearClipPlane = 0.05f;
                    Shoot(camera, Path.Combine(folder, $"{light}_{view}.png"));
                }
            }
            foreach (string shape in Film.Argument("-shapes", "").Split(',').Where(s => s != ""))
            {
                pilot.transform.rotation = Quaternion.Euler(0, toSun + 40, 0);
                idle.SampleAnimation(model, 0.4f);
                for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++) skin.SetBlendShapeWeight(i, skin.sharedMesh.GetBlendShapeName(i).EndsWith(shape) ? 100 : 0);
                Vector3 face = head.position + Vector3.up * 0.05f;
                camera.transform.position = face + Quaternion.Euler(0, -15, 0) * pilot.transform.forward * 1.3f - Vector3.up * 0.04f;
                camera.transform.LookAt(face);
                camera.fieldOfView = 20;
                Shoot(camera, Path.Combine(folder, $"shape_{shape}.png"));
            }
            Debug.Log("Portraits: shapes " + string.Join(" ", Enumerable.Range(0, skin.sharedMesh.blendShapeCount).Select(i => $"{skin.sharedMesh.GetBlendShapeName(i)}={skin.GetBlendShapeWeight(i)}")));
            for (int i = 0; i < skin.sharedMesh.subMeshCount; i++) Debug.Log($"Portraits: {skin.sharedMaterials[i].name} {skin.sharedMesh.GetIndexCount(i) / 3}");
            EditorApplication.Exit(0);
        }

        static void Shoot(Camera camera, string path)
        {
            const int Size = 1000;
            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var request = new RenderPipeline.StandardRequest { destination = target };
            for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = target;
            var picture = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            File.WriteAllBytes(path, picture.EncodeToPNG());
            RenderTexture.active = null;
            Object.DestroyImmediate(target);
        }
    }
}
