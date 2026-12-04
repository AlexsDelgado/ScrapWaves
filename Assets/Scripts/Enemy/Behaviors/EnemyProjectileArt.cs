using UnityEngine;

/// <summary>Render-only skins for enemy hazards. The original roots still own collision, timing and pooling.</summary>
internal static class EnemyProjectileArt
{
    private const string Folder = "EnemyProjectileArt/";
    private static readonly Skin Bomb = new("BombHousing", "BombBrass", "BombArmingLamp");
    private static readonly Skin Spit = new("SpitBody", "SpitMembrane");

    public static bool TryAttachBomb(Transform root) => Bomb.TryAttach(root, "Scrap mine");
    public static bool TryAttachSpit(Transform root) => Spit.TryAttach(root, "Corrosive spit");

    private sealed class Skin
    {
        private readonly string[] _partNames;
        private Mesh[] _meshes;
        private Material[] _materials;

        public Skin(params string[] partNames) => _partNames = partNames;

        public bool TryAttach(Transform root, string visualName)
        {
            if (_meshes == null)
            {
                var meshes = new Mesh[_partNames.Length];
                var materials = new Material[_partNames.Length];
                for (int i = 0; i < _partNames.Length; i++)
                {
                    string path = Folder + _partNames[i];
                    var model = Resources.Load<GameObject>(path);
                    var filter = model != null ? model.GetComponentInChildren<MeshFilter>(true) : null;
                    meshes[i] = filter != null ? filter.sharedMesh : null;
                    materials[i] = Resources.Load<Material>(path + "_Mat");
                    if (meshes[i] == null || materials[i] == null)
                    {
                        Debug.LogWarning($"Enemy projectile art missing: {path}", root);
                        return false;
                    }
                }

                _meshes = meshes;
                _materials = materials;
            }

            var visual = new GameObject(visualName);
            visual.transform.SetParent(root, false);
            for (int i = 0; i < _partNames.Length; i++)
            {
                var part = new GameObject(_partNames[i]);
                part.transform.SetParent(visual.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = _meshes[i];
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _materials[i];
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return true;
        }
    }
}
