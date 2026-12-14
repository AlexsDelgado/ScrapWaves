using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public class EndlessRiftVisualTests
{
    [Test]
    public void BroadRiftUsesParallaxMaterialAndDoesNotAddHazards()
    {
        var origin = new GameObject("Rift origin");
        try
        {
            var visual = EndlessRiftVisual.Create(origin.transform, 0, new Vector2(27.6f, 69f), 35f);
            Assert.That(visual, Is.Not.Null);
            Assert.That(origin.transform.position, Is.EqualTo(Vector3.zero));
            Assert.That(origin.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(origin.GetComponentsInChildren<Light>(), Is.Empty);
            var renderer = visual.GetComponent<MeshRenderer>();
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo("ScrapWaves/GameFeel/Endless Rift"));
            Assert.That(visual.GetComponent<MeshFilter>().sharedMesh.bounds.size.z, Is.GreaterThan(45f));
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            Assert.That(properties.GetVector("_RiftBasis").y, Is.Not.Zero);
            Assert.That(renderer.sharedMaterial.HasProperty("_HazardHalfSize"), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(origin);
        }
    }

    [Test]
    public void DamageFollowsTheRenderedEdgesAndExcludesRaisedPlayers()
    {
        var origin = new GameObject("Rift origin");
        try
        {
            Vector2 size = new(27.6f, 69f);
            Quaternion yaw = Quaternion.Euler(0f, 35f, 0f);
            origin.transform.position = new Vector3(30f, 6f, -20f);
            var visual = EndlessRiftVisual.Create(origin.transform, 0, size, 35f);
            var mesh = visual.GetComponent<MeshFilter>().sharedMesh;
            Vector2[] uv = mesh.uv;
            Vector2[] edges = mesh.uv2;
            Vector3 World(float x, float y, float z) =>
                origin.transform.position + yaw * new Vector3(x * size.x / 2f, y, z * size.y / 2f);

            // Midway between rendered mesh rows, check both sides of the interpolated opening.
            for (int i = 1; i < uv.Length; i++)
            {
                if (uv[i].x != 0f) continue;
                float z = uv[i].y + uv[i - 1].y - 1f;
                if (Mathf.Abs(z) >= .86f) continue;
                Vector2 span = (edges[i] + edges[i - 1]) * .5f;
                Assert.That(visual.ContainsFeet(World(span.x + .01f, 0f, z)), Is.True);
                Assert.That(visual.ContainsFeet(World(span.x - .01f, 0f, z)), Is.False);
                Assert.That(visual.ContainsFeet(World(span.y - .01f, 0f, z)), Is.True);
                Assert.That(visual.ContainsFeet(World(span.y + .01f, 0f, z)), Is.False);
            }
            Assert.That(visual.ContainsFeet(World(0f, 0f, .7f)), Is.True);
            Assert.That(visual.ContainsFeet(World(0f, 0f, .95f)), Is.False);
            Assert.That(visual.ContainsFeet(World(0f, 5f, 0f)), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(origin);
        }
    }
}
