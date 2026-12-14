using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class EnemyProjectileArtTests
{
    [TestCase("BombHousing")]
    [TestCase("BombBrass")]
    [TestCase("BombArmingLamp")]
    [TestCase("SpitBody")]
    [TestCase("SpitMembrane")]
    public void ProjectileArtResourcesContainRenderableMeshes(string part)
    {
        string path = "EnemyProjectileArt/" + part;
        var model = Resources.Load<GameObject>(path);
        Assert.That(model, Is.Not.Null);
        var filter = model.GetComponentInChildren<MeshFilter>(true);
        Assert.That(filter, Is.Not.Null);
        Assert.That(filter.sharedMesh.vertexCount, Is.GreaterThan(12));
        var mat = Resources.Load<Material>(path + "_Mat");
        Assert.That(mat, Is.Not.Null);
        Assert.That(mat.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
    }

    [Test]
    public void SpitSkinsTheOriginalSphereTriggerWithoutChangingItsRadius()
    {
        const float radius = 0.52f;
        var spit = CorrosiveSpitProjectile.Launch(null, Vector3.zero, Vector3.right, 1f, 2f, radius);
        try
        {
            var trigger = spit.GetComponent<SphereCollider>();
            Assert.That(trigger.isTrigger, Is.True);
            Assert.That(trigger.radius * spit.transform.lossyScale.x, Is.EqualTo(radius).Within(0.001f));
            Assert.That(spit.GetComponentsInChildren<Collider>().Length, Is.EqualTo(1));
            Assert.That(spit.GetComponent<Rigidbody>().isKinematic, Is.True);
            Assert.That(spit.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(spit.transform.Find("Corrosive spit").childCount, Is.EqualTo(2));
        }
        finally
        {
            Object.DestroyImmediate(spit.gameObject);
        }
    }

    [Test]
    public void MineSkinAddsNoColliderAndRetainsTheAuthoredFuseAndRadii()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/EnemyC4.prefab");
        var root = Object.Instantiate(prefab);
        try
        {
            var mine = root.GetComponent<EnemyC4>();
            if (root.transform.Find("Scrap mine") == null)
                typeof(EnemyC4).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(mine, null);
            var authored = new SerializedObject(mine);
            Assert.That(authored.FindProperty("_armDelay").floatValue, Is.EqualTo(0.4f));
            Assert.That(authored.FindProperty("_triggerRadius").floatValue, Is.EqualTo(1.6f));
            Assert.That(authored.FindProperty("_explosionRadius").floatValue, Is.EqualTo(3f));
            Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(root.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(root.transform.Find("Scrap mine").childCount, Is.EqualTo(3));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
