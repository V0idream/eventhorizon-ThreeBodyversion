using System;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

namespace GameServices.Captains
{
    public enum CaptainId
    {
        // Stored as integers in ThreeBody.SelectedCaptain; append only.
        ZhangBeihai = 0,
        ChuYan = 1,
        LateSignal = 2,
        Afterbeat = 3,
        LinHui = 4, // Retired for now. Keep the serialized ID reserved.
    }

    public sealed class CaptainDefinition
    {
        public CaptainDefinition(CaptainId id, string name, string skillName, string description, string portraitPath,
            string origin = "星舰地球")
        {
            Id = id;
            Name = name;
            SkillName = skillName;
            Description = description;
            PortraitPath = portraitPath;
            Origin = origin;
        }

        public CaptainId Id { get; }
        public string Name { get; }
        public string SkillName { get; }
        public string Description { get; }
        public string PortraitPath { get; }
        public string Origin { get; }
    }

    /// <summary>
    /// Stores the chosen captain independently from a save slot.  Captain
    /// battle effects are reset by each combat scene; only the choice persists.
    /// </summary>
    public sealed class CaptainService : IInitializable
    {
        public CaptainId Selected { get; private set; } = CaptainId.ZhangBeihai;
        public event Action<CaptainId> Changed;

        public void Initialize()
        {
            var stored = PlayerPrefs.GetInt(SelectedCaptainKey, (int)CaptainId.ZhangBeihai);
            // A retired officer remains a valid old preference, but cannot
            // be appointed. Never overwrite the stored ID just by loading it.
            Selected = IsListed((CaptainId)stored) ? (CaptainId)stored : CaptainId.ZhangBeihai;
        }

        public void Select(CaptainId captain)
        {
            if (!IsListed(captain) || Selected == captain)
                return;

            Selected = captain;
            PlayerPrefs.SetInt(SelectedCaptainKey, (int)captain);
            PlayerPrefs.Save();
            Changed?.Invoke(captain);
        }

        internal static bool IsListed(CaptainId id)
        {
            for (var i = 0; i < Definitions.Count; ++i)
                if (Definitions[i].Id == id)
                    return true;
            return false;
        }

        public CaptainDefinition Get(CaptainId captain)
        {
            for (var i = 0; i < Definitions.Count; i++)
                if (Definitions[i].Id == captain)
                    return Definitions[i];
            return Definitions[0];
        }

        public static IReadOnlyList<CaptainDefinition> Definitions { get; } = new[]
        {
            new CaptainDefinition(
                CaptainId.ZhangBeihai,
                "章北海",
                "走为上策",
                "更换飞船操作瞬间完成。每场战斗限一次：第一艘玩家操控的飞船被击毁时，保留其 10% 装甲并立即进入选择飞船页面。",
                "Textures/Captains/ZhangBeihai"),
            new CaptainDefinition(
                CaptainId.ChuYan,
                "褚岩",
                "黑暗战役",
                "每有一名友军舰船被击毁，当前舰船回复 15% 装甲和 50% 能量；其本局武器伤害提高 20%，最多提高 200%。",
                "Textures/Captains/ChuYan"),
            // These slots reuse the same civilization emblems as the faction panels.
            new CaptainDefinition(
                CaptainId.LateSignal,
                "一三七九号监听员",
                "静默交班",
                "护盾降至 25% 及以下时，隐匿 3 秒。无盾舰改为装甲降至 50% 及以下时触发。冷却 20 秒，每战 2 次。",
                "Textures/Factions/faction_22", "三体文明"),
            new CaptainDefinition(
                CaptainId.Afterbeat,
                "歌者",
                "同拍回声",
                "锁定同一敌舰 2 秒，缺能时每秒回复能量上限的 10%，持续 4 秒。换目标或失锁即停，触发后冷却 12 秒。",
                "Textures/Factions/faction_23", "歌者文明"),
        };

        private const string SelectedCaptainKey = "ThreeBody.SelectedCaptain";
    }
}
