using UnityEngine;

/// <summary>召唤师（召唤物作战：法杖）。职业专属逻辑写在这里。</summary>
public class SummonerCareer : CareerBase
{
    protected override void OnEnterCareer()
    {
        // TODO: 切到召唤师时的专属逻辑（属性加成、被动、技能开关等）
    }

    protected override void OnExitCareer()
    {
        // TODO: 离开召唤师时撤销上面的效果
    }

    protected override void Reset()
    {
        careerType = CareerType.Summoner;
        base.Reset();
    }
}
