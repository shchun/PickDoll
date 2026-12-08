using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PickDoll.Editor
{
    public static class WeekTwentyOneBuilder
    {
        public const string ScenePath = "Assets/PickDoll/Scenes/Week21.unity";
        const string AssetFolder = "Assets/PickDoll/Prizes/Week21";
        const string WeavePath = "Assets/PickDoll/Materials/Week10 Fabric weave.asset";

        public static void BuildManualWindows() =>
            WeekTwentyBuilder.BuildIsolatedManualWindows(ScenePath, "21", "PICKDOLL_WEEK21_MANUAL_PLAYER");

        public static void BuildInputWindows()
        {
            string originalName = PlayerSettings.productName;
            try
            {
                // Unity's native window preferences use the company and product name.
                PlayerSettings.productName = "PickDoll Week21 Input Check";
                WeekTwentyBuilder.BuildIsolatedManualWindows(ScenePath, "21", "PICKDOLL_WEEK21_INPUT_PLAYER", "Input");
            }
            finally
            {
                PlayerSettings.productName = originalName;
            }
        }

        [MenuItem("PickDoll/Week 21/Generate Scene")]
        public static void Generate()
        {
            var scene = EditorSceneManager.OpenScene(WeekTwentyBuilder.ScenePath);
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            var book = cycle.GetComponent<CollectionBook>();
            if (!AssetDatabase.IsValidFolder(AssetFolder))
                AssetDatabase.CreateFolder("Assets/PickDoll/Prizes", "Week21");

            var cream = Fabric("Oat fabric", new Color(.88f, .72f, .53f));
            var thread = Fabric("Espresso thread", new Color(.06f, .028f, .021f), false);
            var cherry = Fabric("Cherry fabric", new Color(.84f, .245f, .29f));
            var mocha = Fabric("Mocha fabric", new Color(.45f, .24f, .15f));
            var tan = Fabric("Caramel thread", new Color(.67f, .40f, .26f), false);
            var pistachio = Fabric("Pistachio fabric", new Color(.64f, .74f, .36f));
            var moss = Fabric("Moss fabric", new Color(.32f, .49f, .26f));
            var sage = Fabric("Sage thread", new Color(.54f, .67f, .35f), false);

            var mushroom = Body(cycle, "cherry_mushroom", "Cherry Mushroom", .09f, .073f, .097f);
            BuildMushroom(mushroom, cherry, cream, thread);
            var hedgehog = Body(cycle, "mocha_hedgehog", "Mocha Hedgehog", .091f, .047f, .106f);
            BuildHedgehog(hedgehog, mocha, cream, tan, thread);
            var turtle = Body(cycle, "pistachio_turtle", "Pistachio Turtle", .092f, .043f, .113f);
            BuildTurtle(turtle, pistachio, moss, sage, thread);

            var additions = new[] { mushroom, hedgehog, turtle };
            var friction = cycle.prizes[0].GetComponent<Collider>().sharedMaterial;
            foreach (var body in additions)
            {
                foreach (var collider in body.GetComponents<Collider>())
                {
                    collider.sharedMaterial = friction;
                    collider.contactOffset = .0015f;
                }
                body.ResetInertiaTensor();
                body.gameObject.SetActive(false);
            }

            // Preserve the seven original slots and both Week20 alternates.
            book.models = book.models.Concat(additions).ToArray();
            cycle.stock.SetAlternatePrizes(book.models.Skip(cycle.prizes.Length).ToArray());
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save the Week21 scene.");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log("PICKDOLL_WEEK21_GENERATED");
        }

        static Rigidbody Body(ClawCycle cycle, string id, string name, float mass, float centerY, float radius)
        {
            string path = AssetFolder + "/" + id + ".asset";
            var definition = AssetDatabase.LoadAssetAtPath<PrizeDefinition>(path);
            if (!definition)
            {
                definition = ScriptableObject.CreateInstance<PrizeDefinition>();
                AssetDatabase.CreateAsset(definition, path);
            }
            definition.speciesId = id;
            definition.displayName = name;
            definition.mass = mass;
            definition.centerOfMass = new Vector3(0, centerY, 0);
            definition.placementRadius = radius;
            EditorUtility.SetDirty(definition);
            AssetDatabase.SaveAssetIfDirty(definition);

            var root = new GameObject(name, typeof(Rigidbody), typeof(PrizeIdentity), typeof(PlushResponse),
                typeof(PrizeDeliveryPresentation));
            var body = root.GetComponent<Rigidbody>();
            body.mass = mass;
            body.centerOfMass = definition.centerOfMass;
            body.linearDamping = .3f;
            body.angularDamping = 1.2f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.solverIterations = 40;
            body.solverVelocityIterations = 20;
            var identity = root.GetComponent<PrizeIdentity>();
            identity.definition = definition;
            identity.displayName = name;
            var skin = new GameObject("Plush skin").transform;
            skin.SetParent(root.transform, false);
            root.GetComponent<PlushResponse>().visual = skin;
            var presentation = root.GetComponent<PrizeDeliveryPresentation>();
            presentation.receiver = cycle.receiver;
            presentation.skin = skin;
            return body;
        }

        static void BuildMushroom(Rigidbody body, Material cherry, Material cream, Material thread)
        {
            var skin = body.GetComponent<PlushResponse>().visual;
            Puff(skin, "Oat stem", cream, new Vector3(0, .053f, 0), new Vector3(.100f, .106f, .090f));
            Puff(skin, "Cherry cap", cherry, new Vector3(0, .110f, 0), new Vector3(.180f, .096f, .153f));
            foreach (float side in new[] { -1f, 1f })
            {
                var dot = Puff(skin, "Cap stitch", cream, new Vector3(side * .047f, .126f, -.060f),
                    new Vector3(.022f, .016f, .006f));
                dot.localRotation = Quaternion.Euler(20f, -side * 28f, 0);
            }
            var topDot = Puff(skin, "Cap stitch", cream, new Vector3(.010f, .150f, -.041f),
                new Vector3(.024f, .018f, .006f));
            topDot.localRotation = Quaternion.Euler(56f, 0, 0);
            Eyes(skin, thread, .019f, .053f, -.042f);
            Puff(skin, "Smile stitch", thread, new Vector3(0, .036f, -.043f), new Vector3(.014f, .004f, .005f));

            Capsule(body, new Vector3(0, .050f, 0), .044f, .101f, 1);
            Capsule(body, new Vector3(0, .109f, 0), .045f, .172f, 0);
            Capsule(body, new Vector3(0, .111f, 0), .044f, .145f, 2);
        }

        static void BuildHedgehog(Rigidbody body, Material mocha, Material cream, Material tan, Material thread)
        {
            var skin = body.GetComponent<PlushResponse>().visual;
            var back = Puff(skin, "Rounded back", mocha, new Vector3(0, .057f, .022f), new Vector3(.155f, .112f, .155f));
            Puff(skin, "Oat face", cream, new Vector3(0, .046f, -.042f), new Vector3(.107f, .078f, .104f));
            Puff(skin, "Tapered snout", cream, new Vector3(0, .037f, -.079f), new Vector3(.055f, .042f, .052f));
            Puff(skin, "Nose stitch", thread, new Vector3(0, .041f, -.104f), new Vector3(.019f, .014f, .012f));
            Eyes(skin, thread, .026f, .058f, -.084f);
            foreach (float side in new[] { -1f, 1f })
            {
                Puff(skin, "Small ear", mocha, new Vector3(side * .049f, .073f, -.037f), new Vector3(.030f, .025f, .025f));
                for (int row = 0; row < 3; row++)
                {
                    var direction = new Vector3(side * .72f, .55f, -.48f + row * .43f);
                    SurfaceStitch(back, "Quill embroidery", tan, direction, new Vector3(.007f, .004f, .016f));
                    direction.x *= .5f;
                    direction.y += .34f;
                    direction.z += .19f;
                    SurfaceStitch(back, "Quill embroidery", tan, direction, new Vector3(.007f, .004f, .016f));
                }
            }

            Capsule(body, new Vector3(0, .055f, .017f), .053f, .159f, 2);
            Capsule(body, new Vector3(0, .055f, .020f), .050f, .147f, 0);
            Capsule(body, new Vector3(0, .042f, -.060f), .034f, .087f, 2);
        }

        static void BuildTurtle(Rigidbody body, Material pistachio, Material moss, Material sage, Material thread)
        {
            var skin = body.GetComponent<PlushResponse>().visual;
            var shell = Puff(skin, "Low shell", moss, new Vector3(0, .050f, .012f), new Vector3(.161f, .106f, .167f));
            Puff(skin, "Pistachio shell rim", pistachio, new Vector3(0, .034f, .011f), new Vector3(.166f, .047f, .164f));
            Puff(skin, "Short head", pistachio, new Vector3(0, .044f, -.073f), new Vector3(.066f, .060f, .069f));
            Eyes(skin, thread, .017f, .052f, -.103f);
            Puff(skin, "Smile stitch", thread, new Vector3(0, .033f, -.106f), new Vector3(.014f, .004f, .004f));
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI / 6;
                var direction = new Vector3(.56f * Mathf.Cos(angle), .70f, .58f * Mathf.Sin(angle));
                SurfaceStitch(shell, "Shell embroidery", sage, direction, new Vector3(.010f, .004f, .010f));
            }
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -.038f, .060f })
                {
                    var foot = new Vector3(side * .065f, .019f, z);
                    Puff(skin, "Short foot", pistachio, foot, new Vector3(.051f, .040f, .045f));
                    Capsule(body, foot, .020f, .049f, 0);
                }
            }

            Capsule(body, new Vector3(0, .051f, .011f), .048f, .156f, 0);
            Capsule(body, new Vector3(0, .050f, .013f), .048f, .161f, 2);
            Capsule(body, new Vector3(0, .043f, -.073f), .028f, .067f, 2);
        }

        static void Eyes(Transform skin, Material thread, float x, float y, float z)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                var eye = Puff(skin, "Oval eye stitch", thread, new Vector3(side * x, y, z), new Vector3(.013f, .016f, .007f));
                eye.localRotation = Quaternion.Euler(0, -side * 24f, 0);
            }
        }

        static void SurfaceStitch(Transform surface, string name, Material material, Vector3 direction, Vector3 size)
        {
            var radii = surface.localScale * .5f;
            var radial = direction.normalized;
            var normal = new Vector3(radial.x / radii.x, radial.y / radii.y, radial.z / radii.z).normalized;
            var position = surface.localPosition + Vector3.Scale(radial, radii) - normal * .001f;
            var stitch = Puff(surface.parent, name, material, position, size);
            stitch.localRotation = Quaternion.FromToRotation(Vector3.up, normal);
        }

        static Transform Puff(Transform parent, string name, Material material, Vector3 position, Vector3 size)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            UnityEngine.Object.DestroyImmediate(part.GetComponent<SphereCollider>());
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part.transform;
        }

        static void Capsule(Rigidbody body, Vector3 center, float radius, float height, int direction)
        {
            var collider = body.gameObject.AddComponent<CapsuleCollider>();
            collider.center = center;
            collider.radius = radius;
            collider.height = height;
            collider.direction = direction;
        }

        static Material Fabric(string name, Color color, bool woven = true)
        {
            string path = AssetFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            var weave = woven ? AssetDatabase.LoadAssetAtPath<Texture2D>(WeavePath) : null;
            var tiling = woven ? new Vector2(4f, 3f) : Vector2.one;
            material.color = color;
            material.SetColor("_Color", color);
            material.SetFloat("_Smoothness", woven ? .08f : 0f);
            material.SetFloat("_SpecularHighlights", 0f);
            material.SetFloat("_EnvironmentReflections", 0f);
            // Match the existing plush treatment for self-shadow artifacts on overlapping parts.
            material.SetFloat("_ReceiveShadows", 0f);
            material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            material.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            foreach (string property in new[] { "_BaseMap", "_MainTex" })
            {
                material.SetTexture(property, weave);
                material.SetTextureScale(property, tiling);
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }
    }
}
