using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Project.Library.EventStory;

namespace AbyssCGUnlock.Patches;

/// <summary>
/// 仅登记原本被游戏锁定的活动/其他剧情，使 NovelReadBypassPatch 只拦截本地解锁的条目，
/// 不影响玩家已合法解锁条目的正常已读上报与初回报酬领取。
/// </summary>
internal static class LocalEventStoryRegistry
{
    private static readonly object Gate = new();
    private static readonly HashSet<(int NovelType, long NovelId)> Unlocked = new();

    internal static bool Record(int novelType, long novelId)
    {
        lock (Gate)
        {
            return Unlocked.Add((novelType, novelId));
        }
    }

    internal static bool Remove(int novelType, long novelId)
    {
        lock (Gate)
        {
            return Unlocked.Remove((novelType, novelId));
        }
    }

    internal static bool IsLocallyUnlocked(int novelType, long novelId)
    {
        lock (Gate)
        {
            return Unlocked.Contains((novelType, novelId));
        }
    }

    internal static void Clear()
    {
        lock (Gate)
        {
            Unlocked.Clear();
        }
    }
}

/// <summary>
/// 本地解锁活动剧情回放（Project.Library.EventStory）中未解锁的剧情条目。
/// LibraryEventListModel.CreateModels 已从 MNovelEvents / MNovelOthers 构建全部条目，
/// 锁定状态由 LibraryEventNovelListContentView.UpdateView(LibraryEventNovelModel) 根据
/// model.IsOpen 控制锁图标、缩略图与阅读按钮可交互性。
/// </summary>
internal static class EventStoryUnlockPatch
{
    internal static MethodBase TargetMethod()
    {
        return AccessTools.Method(
            typeof(LibraryEventNovelListContentView),
            nameof(LibraryEventNovelListContentView.UpdateView),
            new[] { typeof(LibraryEventNovelModel) });
    }

    internal static void Prefix(LibraryEventNovelModel model, out bool __state)
    {
        __state = false;
        if (model == null)
        {
            return;
        }

        bool gameUnlocked = model._IsOpen_k__BackingField;
        int novelType = (int)model._NovelType_k__BackingField;
        long novelId = model._NovelMasterId_k__BackingField;

        if (UnlockPolicy.ShouldRecordLocallyUnlockedEventStory(
                gameUnlocked,
                PluginConfig.EnableEventStoryUnlock.Value,
                PluginConfig.EnableNovelReadBypass.Value))
        {
            bool firstRecorded = LocalEventStoryRegistry.Record(novelType, novelId);
            model._IsOpen_k__BackingField = true;
            __state = true;

            if (firstRecorded)
            {
                CgUnlockPlugin.LogSource.LogInfo(
                    $"[CGUnlock] 活动剧情回放已本地解锁: type={model._NovelType_k__BackingField}, id={novelId}, title={model._Title_k__BackingField}");
            }
        }
        else
        {
            LocalEventStoryRegistry.Remove(novelType, novelId);
        }
    }

    internal static void Finalizer(LibraryEventNovelModel model, bool __state)
    {
        if (__state && model != null)
        {
            model._IsOpen_k__BackingField = false;
        }
    }
}
