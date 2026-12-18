using Godot;

namespace LetTheDeadManTalk.UI;

// Root-level persistent owner for modal windows (Inventory, Passive Tree) so they stay open
// seamlessly during MainArena auto-transitions between maps.
public static class PersistentUiRegistry
{
    private static InventoryWindowUi? _inventory;
    private static PassiveTreeWindowUi? _passiveTree;
    private static ProgressionBannerUi? _progressionBanner;

    public static InventoryWindowUi GetInventory(SceneTree tree)
    {
        if (_inventory != null && GodotObject.IsInstanceValid(_inventory))
        {
            return _inventory;
        }

        _inventory = tree.Root.GetNodeOrNull<InventoryWindowUi>("PersistentInventoryWindow");
        if (_inventory == null)
        {
            _inventory = new InventoryWindowUi { Name = "PersistentInventoryWindow" };
            tree.Root.CallDeferred(Node.MethodName.AddChild, _inventory);
        }

        return _inventory;
    }

    public static PassiveTreeWindowUi GetPassiveTree(SceneTree tree)
    {
        if (_passiveTree != null && GodotObject.IsInstanceValid(_passiveTree))
        {
            return _passiveTree;
        }

        _passiveTree = tree.Root.GetNodeOrNull<PassiveTreeWindowUi>("PersistentPassiveTreeWindow");
        if (_passiveTree == null)
        {
            _passiveTree = new PassiveTreeWindowUi { Name = "PersistentPassiveTreeWindow" };
            tree.Root.CallDeferred(Node.MethodName.AddChild, _passiveTree);
        }

        return _passiveTree;
    }

    public static ProgressionBannerUi GetProgressionBanner(SceneTree tree)
    {
        if (_progressionBanner != null && GodotObject.IsInstanceValid(_progressionBanner))
        {
            return _progressionBanner;
        }

        _progressionBanner = tree.Root.GetNodeOrNull<ProgressionBannerUi>("PersistentProgressionBanner");
        if (_progressionBanner == null)
        {
            _progressionBanner = new ProgressionBannerUi { Name = "PersistentProgressionBanner" };
            tree.Root.CallDeferred(Node.MethodName.AddChild, _progressionBanner);
        }

        return _progressionBanner;
    }

    public static void CloseAll()
    {
        if (_inventory != null && GodotObject.IsInstanceValid(_inventory)) _inventory.Close();
        if (_passiveTree != null && GodotObject.IsInstanceValid(_passiveTree)) _passiveTree.Close();
    }
}
