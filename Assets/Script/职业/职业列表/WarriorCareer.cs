using UnityEngine;

/// <summary>战士（近战坦克：剑 + 盾）。职业专属逻辑写在这里。</summary>
public class WarriorCareer : CareerBase
{
    protected override void OnEnterCareer()
    {
        // TODO: 切到战士时的专属逻辑（属性加成、被动、技能开关等）
    }

    protected override void OnExitCareer()
    {
        // TODO: 离开战士时撤销上面的效果
    }

    protected override void Reset()
    {
        careerType = CareerType.Warrior;
        base.Reset();
    }
}
