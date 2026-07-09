using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using OniProfiler.Core;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace OniProfiler.Timing
{
	public static class PlayerLoopTimings
	{
		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_Initialization
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_Initialization
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_EarlyUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_EarlyUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_FixedUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_FixedUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_PreUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_PreUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_Update
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_Update
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_PreLateUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_PreLateUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_PostLateUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_PostLateUpdate
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_UpdateScriptRun
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_UpdateScriptRun
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_UpdateDirector
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_UpdateDirector
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniBegin_UpdateCoroutines
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniEnd_UpdateCoroutines
		{
		}

		[StructLayout(LayoutKind.Sequential, Size = 1)]
		private struct OniFrameEnd
		{
		}

		private struct PhaseMapping
		{
			public Type UnityType;

			public int Index;

			public Type BeginType;

			public Type EndType;
		}

		[Serializable]
		[CompilerGenerated]
		private sealed class _003C_003Ec
		{
			public static readonly _003C_003Ec _003C_003E9 = new _003C_003Ec();

			public static PlayerLoopSystem.UpdateFunction _003C_003E9__35_8;

			internal void _003CInject_003Eb__35_8()
			{
				frameEndCallback?.Invoke();
			}
		}

		private static readonly int PhaseCount = 10;

		private static readonly long[] phaseStartTs = new long[PhaseCount];

		private static readonly double[] phaseDurationMs = new double[PhaseCount];

		private static readonly double[] snapshotMs = new double[PhaseCount];

		private static double ticksToMs;

		private static bool injected;

		private static System.Action frameEndCallback;

		private static readonly HashSet<Type> markerTypes = new HashSet<Type>
		{
			typeof(OniBegin_Initialization),
			typeof(OniEnd_Initialization),
			typeof(OniBegin_EarlyUpdate),
			typeof(OniEnd_EarlyUpdate),
			typeof(OniBegin_FixedUpdate),
			typeof(OniEnd_FixedUpdate),
			typeof(OniBegin_PreUpdate),
			typeof(OniEnd_PreUpdate),
			typeof(OniBegin_Update),
			typeof(OniEnd_Update),
			typeof(OniBegin_PreLateUpdate),
			typeof(OniEnd_PreLateUpdate),
			typeof(OniBegin_PostLateUpdate),
			typeof(OniEnd_PostLateUpdate),
			typeof(OniBegin_UpdateScriptRun),
			typeof(OniEnd_UpdateScriptRun),
			typeof(OniBegin_UpdateDirector),
			typeof(OniEnd_UpdateDirector),
			typeof(OniBegin_UpdateCoroutines),
			typeof(OniEnd_UpdateCoroutines),
			typeof(OniFrameEnd)
		};

		private static readonly PhaseMapping[] phaseMappings = new PhaseMapping[7]
		{
			new PhaseMapping
			{
				UnityType = typeof(Initialization),
				Index = 0,
				BeginType = typeof(OniBegin_Initialization),
				EndType = typeof(OniEnd_Initialization)
			},
			new PhaseMapping
			{
				UnityType = typeof(EarlyUpdate),
				Index = 1,
				BeginType = typeof(OniBegin_EarlyUpdate),
				EndType = typeof(OniEnd_EarlyUpdate)
			},
			new PhaseMapping
			{
				UnityType = typeof(FixedUpdate),
				Index = 2,
				BeginType = typeof(OniBegin_FixedUpdate),
				EndType = typeof(OniEnd_FixedUpdate)
			},
			new PhaseMapping
			{
				UnityType = typeof(PreUpdate),
				Index = 3,
				BeginType = typeof(OniBegin_PreUpdate),
				EndType = typeof(OniEnd_PreUpdate)
			},
			new PhaseMapping
			{
				UnityType = typeof(Update),
				Index = 4,
				BeginType = typeof(OniBegin_Update),
				EndType = typeof(OniEnd_Update)
			},
			new PhaseMapping
			{
				UnityType = typeof(PreLateUpdate),
				Index = 5,
				BeginType = typeof(OniBegin_PreLateUpdate),
				EndType = typeof(OniEnd_PreLateUpdate)
			},
			new PhaseMapping
			{
				UnityType = typeof(PostLateUpdate),
				Index = 6,
				BeginType = typeof(OniBegin_PostLateUpdate),
				EndType = typeof(OniEnd_PostLateUpdate)
			}
		};

		public static bool IsInjected => injected;

		public static double GetPhaseMs(LoopPhase phase)
		{
			return snapshotMs[(int)phase];
		}

		public static void SetFrameEndCallback(System.Action callback)
		{
			frameEndCallback = callback;
		}

		public static void Inject(bool dumpPlayerLoopTree)
		{
			//IL_001d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0022: Unknown result type (might be due to invalid IL or missing references)
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
			//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
			//IL_00de: Expected O, but got Unknown
			//IL_00de: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e0: Unknown result type (might be due to invalid IL or missing references)
			//IL_00fe: Unknown result type (might be due to invalid IL or missing references)
			//IL_011c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0126: Expected O, but got Unknown
			//IL_0126: Unknown result type (might be due to invalid IL or missing references)
			//IL_0128: Unknown result type (might be due to invalid IL or missing references)
			//IL_049b: Unknown result type (might be due to invalid IL or missing references)
			//IL_042e: Unknown result type (might be due to invalid IL or missing references)
			//IL_01bb: Unknown result type (might be due to invalid IL or missing references)
			//IL_046b: Unknown result type (might be due to invalid IL or missing references)
			//IL_046d: Unknown result type (might be due to invalid IL or missing references)
			//IL_045b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0460: Unknown result type (might be due to invalid IL or missing references)
			//IL_0466: Expected O, but got Unknown
			//IL_01fb: Unknown result type (might be due to invalid IL or missing references)
			//IL_021c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0226: Expected O, but got Unknown
			//IL_0226: Unknown result type (might be due to invalid IL or missing references)
			//IL_0233: Unknown result type (might be due to invalid IL or missing references)
			//IL_0254: Unknown result type (might be due to invalid IL or missing references)
			//IL_025e: Expected O, but got Unknown
			//IL_025e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0297: Unknown result type (might be due to invalid IL or missing references)
			//IL_02b8: Unknown result type (might be due to invalid IL or missing references)
			//IL_02c2: Expected O, but got Unknown
			//IL_02c2: Unknown result type (might be due to invalid IL or missing references)
			//IL_02cf: Unknown result type (might be due to invalid IL or missing references)
			//IL_02f0: Unknown result type (might be due to invalid IL or missing references)
			//IL_02fa: Expected O, but got Unknown
			//IL_02fa: Unknown result type (might be due to invalid IL or missing references)
			//IL_0332: Unknown result type (might be due to invalid IL or missing references)
			//IL_0353: Unknown result type (might be due to invalid IL or missing references)
			//IL_035d: Expected O, but got Unknown
			//IL_035d: Unknown result type (might be due to invalid IL or missing references)
			//IL_036a: Unknown result type (might be due to invalid IL or missing references)
			//IL_038b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0395: Expected O, but got Unknown
			//IL_0395: Unknown result type (might be due to invalid IL or missing references)
			if (injected)
			{
				return;
			}
			ticksToMs = 1000.0 / (double)Stopwatch.Frequency;
			PlayerLoopSystem currentPlayerLoop = PlayerLoop.GetCurrentPlayerLoop();
			PlayerLoopSystem[] subSystemList = currentPlayerLoop.subSystemList;
			if (subSystemList == null)
			{
				Debug.LogWarning((object)"[OniProfiler] PlayerLoop has no subsystems — cannot inject phase timing");
				return;
			}
			int num = 0;
			for (int i = 0; i < subSystemList.Length; i++)
			{
				PhaseMapping[] array = phaseMappings;
				for (int j = 0; j < array.Length; j++)
				{
					PhaseMapping phaseMapping = array[j];
					if (!(subSystemList[i].type != phaseMapping.UnityType))
					{
						PlayerLoopSystem[] array2 = subSystemList[i].subSystemList ?? Array.Empty<PlayerLoopSystem>();
						PlayerLoopSystem[] array3 = (PlayerLoopSystem[])(object)new PlayerLoopSystem[array2.Length + 2];
						int idx = phaseMapping.Index;
						array3[0] = new PlayerLoopSystem
						{
							type = phaseMapping.BeginType,
							updateDelegate = (PlayerLoopSystem.UpdateFunction)delegate
							{
								phaseStartTs[idx] = Stopwatch.GetTimestamp();
							}
						};
						Array.Copy(array2, 0, array3, 1, array2.Length);
						array3[array3.Length - 1] = new PlayerLoopSystem
						{
							type = phaseMapping.EndType,
							updateDelegate = (PlayerLoopSystem.UpdateFunction)delegate
							{
								long num6 = Stopwatch.GetTimestamp() - phaseStartTs[idx];
								phaseDurationMs[idx] = (double)num6 * ticksToMs;
							}
						};
						subSystemList[i].subSystemList = array3;
						num++;
						break;
					}
				}
			}
			for (int num2 = 0; num2 < subSystemList.Length; num2++)
			{
				if (subSystemList[num2].type != typeof(Update))
				{
					continue;
				}
				PlayerLoopSystem[] subSystemList2 = subSystemList[num2].subSystemList;
				if (subSystemList2 == null)
				{
					break;
				}
				List<PlayerLoopSystem> list = new List<PlayerLoopSystem>(subSystemList2);
				for (int num3 = list.Count - 1; num3 >= 0; num3--)
				{
					switch (list[num3].type?.Name)
					{
					case "ScriptRunBehaviourUpdate":
					{
						int idx4 = 7;
						list.Insert(num3 + 1, new PlayerLoopSystem
						{
							type = typeof(OniEnd_UpdateScriptRun),
							updateDelegate = (PlayerLoopSystem.UpdateFunction)delegate
							{
								long num6 = Stopwatch.GetTimestamp() - phaseStartTs[idx4];
								phaseDurationMs[idx4] = (double)num6 * ticksToMs;
							}
						});
						list.Insert(num3, new PlayerLoopSystem
						{
							type = typeof(OniBegin_UpdateScriptRun),
							updateDelegate = (PlayerLoopSystem.UpdateFunction)delegate
							{
								phaseStartTs[idx4] = Stopwatch.GetTimestamp();
							}
						});
						num++;
						break;
					}
					case "ScriptRunDelayedDynamicFrameRate":
					{
						int idx3 = 9;
						list.Insert(num3 + 1, new PlayerLoopSystem
						{
							type = typeof(OniEnd_UpdateCoroutines),
							updateDelegate = (PlayerLoopSystem.UpdateFunction)delegate
							{
								long num6 = Stopwatch.GetTimestamp() - phaseStartTs[idx3];
								phaseDurationMs[idx3] = (double)num6 * ticksToMs;
							}
						});
						list.Insert(num3, new PlayerLoopSystem
						{
							type = typeof(OniBegin_UpdateCoroutines),
							updateDelegate = (PlayerLoopSystem.UpdateFunction)delegate
							{
								phaseStartTs[idx3] = Stopwatch.GetTimestamp();
							}
						});
						num++;
						break;
					}
					case "DirectorUpdate":
					{
						int idx2 = 8;
						list.Insert(num3 + 1, new PlayerLoopSystem
						{
							type = typeof(OniEnd_UpdateDirector),
							updateDelegate = (PlayerLoopSystem.UpdateFunction)delegate
							{
								long num6 = Stopwatch.GetTimestamp() - phaseStartTs[idx2];
								phaseDurationMs[idx2] = (double)num6 * ticksToMs;
							}
						});
						list.Insert(num3, new PlayerLoopSystem
						{
							type = typeof(OniBegin_UpdateDirector),
							updateDelegate = (PlayerLoopSystem.UpdateFunction)delegate
							{
								phaseStartTs[idx2] = Stopwatch.GetTimestamp();
							}
						});
						num++;
						break;
					}
					}
				}
				subSystemList[num2].subSystemList = list.ToArray();
				break;
			}
			for (int num4 = 0; num4 < subSystemList.Length; num4++)
			{
				if (subSystemList[num4].type != typeof(PostLateUpdate))
				{
					continue;
				}
				PlayerLoopSystem[] subSystemList3 = subSystemList[num4].subSystemList;
				PlayerLoopSystem[] array4 = (PlayerLoopSystem[])(object)new PlayerLoopSystem[subSystemList3.Length + 1];
				Array.Copy(subSystemList3, array4, subSystemList3.Length);
				int num5 = subSystemList3.Length;
				PlayerLoopSystem val = new PlayerLoopSystem
				{
					type = typeof(OniFrameEnd)
				};
				object obj = _003C_003Ec._003C_003E9__35_8;
				if (obj == null)
				{
					PlayerLoopSystem.UpdateFunction val2 = delegate
					{
						frameEndCallback?.Invoke();
					};
					_003C_003Ec._003C_003E9__35_8 = val2;
					obj = (object)val2;
				}
				val.updateDelegate = (PlayerLoopSystem.UpdateFunction)obj;
				array4[num5] = val;
				subSystemList[num4].subSystemList = array4;
				break;
			}
			currentPlayerLoop.subSystemList = subSystemList;
			PlayerLoop.SetPlayerLoop(currentPlayerLoop);
			injected = true;
			Debug.Log((object)$"[OniProfiler] PlayerLoop phase timing injected ({num}/{PhaseCount} phases)");
			if (dumpPlayerLoopTree)
			{
				DumpPlayerLoopTree();
			}
		}

		public static void Remove()
		{
			//IL_000e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0013: Unknown result type (might be due to invalid IL or missing references)
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			//IL_010f: Unknown result type (might be due to invalid IL or missing references)
			//IL_00d5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00da: Unknown result type (might be due to invalid IL or missing references)
			if (!injected)
			{
				return;
			}
			frameEndCallback = null;
			PlayerLoopSystem currentPlayerLoop = PlayerLoop.GetCurrentPlayerLoop();
			PlayerLoopSystem[] subSystemList = currentPlayerLoop.subSystemList;
			if (subSystemList == null)
			{
				return;
			}
			for (int i = 0; i < subSystemList.Length; i++)
			{
				PlayerLoopSystem[] subSystemList2 = subSystemList[i].subSystemList;
				if (subSystemList2 == null)
				{
					continue;
				}
				int num = 0;
				for (int j = 0; j < subSystemList2.Length; j++)
				{
					if (subSystemList2[j].type != null && markerTypes.Contains(subSystemList2[j].type))
					{
						num++;
					}
				}
				if (num == 0)
				{
					continue;
				}
				PlayerLoopSystem[] array = (PlayerLoopSystem[])(object)new PlayerLoopSystem[subSystemList2.Length - num];
				int num2 = 0;
				for (int k = 0; k < subSystemList2.Length; k++)
				{
					if (!(subSystemList2[k].type != null) || !markerTypes.Contains(subSystemList2[k].type))
					{
						array[num2++] = subSystemList2[k];
					}
				}
				subSystemList[i].subSystemList = array;
			}
			currentPlayerLoop.subSystemList = subSystemList;
			PlayerLoop.SetPlayerLoop(currentPlayerLoop);
			injected = false;
			Array.Clear(snapshotMs, 0, PhaseCount);
			Array.Clear(phaseDurationMs, 0, PhaseCount);
			Debug.Log((object)"[OniProfiler] PlayerLoop phase timing removed");
		}

		public static void CommitFrame()
		{
			Array.Copy(phaseDurationMs, snapshotMs, PhaseCount);
		}

		private static void DumpPlayerLoopTree()
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			PlayerLoopSystem currentPlayerLoop = PlayerLoop.GetCurrentPlayerLoop();
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("[OniProfiler] PlayerLoop tree:");
			DumpSystem(currentPlayerLoop, stringBuilder, 0);
			string text = stringBuilder.ToString();
			Debug.Log((object)text);
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				Directory.CreateDirectory(outputDirectory);
				File.WriteAllText(Path.Combine(outputDirectory, "playerloop_dump.txt"), text);
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to write PlayerLoop dump: " + ex.Message));
			}
		}

		private static void DumpSystem(PlayerLoopSystem system, StringBuilder sb, int depth)
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			//IL_003b: Unknown result type (might be due to invalid IL or missing references)
			//IL_001b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0043: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0050: Unknown result type (might be due to invalid IL or missing references)
			if (system.type != null)
			{
				sb.Append(' ', depth * 2);
				sb.AppendLine(system.type.FullName ?? system.type.Name);
			}
			if (system.subSystemList != null)
			{
				PlayerLoopSystem[] subSystemList = system.subSystemList;
				for (int i = 0; i < subSystemList.Length; i++)
				{
					DumpSystem(subSystemList[i], sb, depth + 1);
				}
			}
		}

		public static string GetPhaseName(LoopPhase phase)
		{
			return phase switch
			{
				LoopPhase.Initialization => "Initialization", 
				LoopPhase.EarlyUpdate => "EarlyUpdate", 
				LoopPhase.FixedUpdate => "FixedUpdate", 
				LoopPhase.PreUpdate => "PreUpdate", 
				LoopPhase.Update => "Update", 
				LoopPhase.PreLateUpdate => "PreLateUpdate", 
				LoopPhase.PostLateUpdate => "PostLateUpdate", 
				LoopPhase.UpdateScriptRun => "UpdateScriptRun", 
				LoopPhase.UpdateDirector => "UpdateDirector", 
				LoopPhase.UpdateCoroutines => "UpdateCoroutines", 
				_ => phase.ToString(), 
			};
		}
	}
}
