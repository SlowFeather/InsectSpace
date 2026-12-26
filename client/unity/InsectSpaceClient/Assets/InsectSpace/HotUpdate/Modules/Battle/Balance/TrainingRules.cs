using System;
using InsectSpace.Config;
using InsectSpace.Simulation;

namespace InsectSpace.Balance
{
    public static class TrainingRules
    {
        public static MoonlightBattleRules From(Tables tables)
        {
            var rule = tables.TbBattleRule.GetOrDefault(1) ?? throw new InvalidOperationException("Missing battle rule 1.");
            var skill = tables.TbBattleSkill.GetOrDefault("moon-blade") ?? throw new InvalidOperationException("Missing moon-blade skill.");
            if (skill.TargetCount != 1 || skill.ResourceCost > rule.MaxResource ||
                rule.ResourceRegenPerFrame > int.MaxValue - rule.MaxResource)
                throw new InvalidOperationException("Invalid single-target training skill.");
            return new MoonlightBattleRules(rule.PlayerMaxHp, rule.MonsterMaxHp, rule.AutoAttackDamage, rule.AutoAttackIntervalFrames,
                rule.MonsterAttackDamage, rule.MonsterAttackIntervalFrames, rule.MaxResource, rule.ResourceRegenPerFrame,
                skill.Damage, skill.CooldownFrames, skill.ResourceCost, skill.GuId, skill.Id, skill.Name);
        }
    }
}
