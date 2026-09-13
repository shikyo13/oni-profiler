using System.Collections.Generic;
using UnityEngine;

namespace OniProfiler.Census
{
	public static class NavTypeBreakdown
	{
		public static bool TryCountFlyers(IList<MinionIdentity> liveMinions, out int count)
		{
			//IL_0035: Unknown result type (might be due to invalid IL or missing references)
			//IL_003b: Invalid comparison between Unknown and I4
			if (liveMinions == null || liveMinions.Count == 0)
			{
				count = 0;
				return liveMinions != null;
			}
			count = 0;
			for (int i = 0; i < liveMinions.Count; i++)
			{
				MinionIdentity val = liveMinions[i];
				if ((Object)(object)val == (Object)null)
				{
					return false;
				}
				Navigator component = ((Component)val).GetComponent<Navigator>();
				if ((Object)(object)component == (Object)null)
				{
					return false;
				}
				if (component.CurrentNavType == NavType.Hover)
				{
					count++;
				}
			}
			return true;
		}
	}
}
