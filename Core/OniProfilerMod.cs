using HarmonyLib;
using KMod;
using OniProfiler.Config;
using OniProfiler.Memory;
using PeterHan.PLib.Actions;
using PeterHan.PLib.Core;
using PeterHan.PLib.Options;

namespace OniProfiler.Core
{
	public sealed class OniProfilerMod : UserMod2
	{
		public static OniProfilerMod Instance { get; private set; }

		public static PAction ToggleAction { get; private set; }

		public override void OnLoad(Harmony harmony)
		{
			Instance = this;
			base.OnLoad(harmony);
			PUtil.InitLibrary();
			new POptions().RegisterOptions((UserMod2)(object)this, typeof(OniProfilerOptions));
			ToggleAction = new PActionManager().CreateAction("OniProfiler.TogglePanel", "Toggle OniProfiler", new PKeyBinding(KKeyCode.BackQuote, Modifier.None));
			GCMonitor.LogCapabilities();
		}
	}
}
