var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var catalog = UnityEngine.Resources.Load<TerrariaMod.Data.GameContentCatalog>("GameContentCatalog");
if (catalog == null) throw new System.Exception("Missing GameContentCatalog");
TerrariaMod.Editor.VisualFramingValidation.Validate();
var root = new UnityEngine.GameObject("PlayerAnimationVerification");
root.SetActive(false);
int checkedPoses = 0;
try {
    var player = root.AddComponent<TerrariaMod.Player.PlayerController2D>();
    var type = player.GetType();
    type.GetField("_catalog", flags).SetValue(player, catalog);
    type.GetMethod("BuildCharacterVisuals", flags).Invoke(player, null);
    var apply = type.GetMethod("ApplyCompositeFrames", flags);
    var visuals = root.transform.Find("Visuals");
    foreach (int frame in new[] { 0, 1, 2, 3, 4, 5, 7, 10, 14, 19 }) {
        TerrariaMod.Player.PlayerAnimationState.CompositeFrame(frame, out int col, out int front, out int back);
        apply.Invoke(player, new object[] { frame, col, front, col, back, false });
        var skin = visuals.Find("RiderRoot/BobRoot/FrontArmSkin").GetComponent<UnityEngine.SpriteRenderer>().sprite;
        var rear = visuals.Find("RiderRoot/BobRoot/BackHand").GetComponent<UnityEngine.SpriteRenderer>().sprite;
        var hair = visuals.Find("RiderRoot/Hair").GetComponent<UnityEngine.SpriteRenderer>().sprite;
        if (skin == null || skin.texture.name != "Player_0_7" || skin.rect.x != col * 40 || skin.rect.y != 224 - (front + 1) * 56)
            throw new System.Exception("Wrong front-arm sprite at " + frame);
        if (rear == null || rear.texture.name != "Player_0_7" || rear.rect.y != 224 - (back + 1) * 56)
            throw new System.Exception("Wrong rear-arm sprite at " + frame);
        if (hair == null || hair.rect.y != 784 - (System.Math.Max(0, frame - 6) + 1) * 56)
            throw new System.Exception("Wrong hair sprite at " + frame);
        checkedPoses++;
    }
    var armor = (UnityEngine.Sprite[,])type.GetMethod("GetBodyArmorGrid", flags).Invoke(player, new object[] { 1 });
    if (armor == null || armor[0,0] == null) throw new System.Exception("Upper-body armor did not bind");
    return new { passed = true, checkedPoses, armorTexture = armor[0,0].texture.name, project = UnityEngine.Application.dataPath };
} finally { UnityEngine.Object.DestroyImmediate(root); }
