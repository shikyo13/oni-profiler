using System.Collections.Generic;
using UnityEngine;

namespace OniProfiler.Census
{
	public static class NavTypeBreakdown
	{
		public static int CountFlyers(IList<MinionIdentity> liveMinions)
		{
			//IL_0035: Unknown result type (might be due to invalid IL or missing references)
			//IL_003b: Invalid comparison between Unknown and I4
			if (liveMinions == null || liveMinions.Count == 0)
			{
				return 0;
			}
			int num = 0;
			for (int i = 0; i < liveMinions.Count; i++)
			{
				MinionIdentity val = liveMinions[i];
				if (!((Object)(object)val == (Object)null))
				{
					Navigator component = ((Component)val).GetComponent<Navigator>();
					if ((Object)(object)component != (Object)null && (int)component.CurrentNavType == 5)
					{
						num++;
					}
				}
			}
			return num;
		}
	}
}
