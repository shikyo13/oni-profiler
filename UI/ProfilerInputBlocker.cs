using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniProfiler.UI
{
	internal sealed class ProfilerInputBlocker
	{
		private readonly GameObject root;

		private readonly RectTransform blockerRect;

		internal ProfilerInputBlocker(Transform owner)
		{
			root = new GameObject("OniProfiler Input Blocker", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
			root.hideFlags = HideFlags.HideAndDontSave;
			root.transform.SetParent(owner, false);
			int uiLayer = LayerMask.NameToLayer("UI");
			if (uiLayer >= 0)
			{
				root.layer = uiLayer;
			}

			Canvas canvas = root.GetComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.overrideSorting = true;
			canvas.sortingOrder = short.MaxValue;

			GameObject blocker = new GameObject("Raycast Target", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
			blocker.hideFlags = HideFlags.HideAndDontSave;
			blocker.transform.SetParent(root.transform, false);
			blocker.layer = root.layer;
			blockerRect = blocker.GetComponent<RectTransform>();
			blockerRect.anchorMin = Vector2.zero;
			blockerRect.anchorMax = Vector2.zero;
			blockerRect.pivot = Vector2.zero;

			Image image = blocker.GetComponent<Image>();
			image.color = Color.clear;
			image.raycastTarget = true;
			root.SetActive(false);
		}

		internal void SetVisible(bool visible)
		{
			if (root != null && root.activeSelf != visible)
			{
				root.SetActive(visible);
			}
		}

		internal void Sync(Rect windowRect)
		{
			if (root == null)
			{
				return;
			}

			float bottom = Screen.height - windowRect.y - windowRect.height;
			blockerRect.anchoredPosition = new Vector2(windowRect.x, bottom);
			blockerRect.sizeDelta = new Vector2(windowRect.width, windowRect.height);
		}

		internal void Dispose()
		{
			if (root != null)
			{
				Object.Destroy(root);
			}
		}
	}

	[HarmonyPatch(typeof(KInputController), "QueueButtonEvent_Internal")]
	internal static class ProfilerPhysicalMouseInputPatch
	{
		[HarmonyPriority(Priority.First)]
		private static bool Prefix(KInputController.KeyDef key_def, bool is_down)
		{
			if (key_def == null || !ProfilerOverlay.IsMouseInputKey(key_def.mKeyCode))
			{
				return true;
			}

			if (!ProfilerOverlay.TryConsumeGameMouseEvent(key_def.mKeyCode, is_down))
			{
				return true;
			}

			// QueueButtonEvent_Internal normally maintains this latch. Keep it in sync
			// so ONI still observes the physical release for an intercepted press.
			if (ProfilerOverlay.IsMouseButtonKey(key_def.mKeyCode))
			{
				key_def.mIsDown = is_down;
			}
			return false;
		}
	}

	[HarmonyPatch(typeof(KInputHandler), nameof(KInputHandler.HandleKeyDown))]
	internal static class ProfilerInputKeyDownPatch
	{
		[HarmonyPriority(Priority.First)]
		private static bool Prefix(KButtonEvent e)
		{
			if (ProfilerOverlay.TryHandleToggle(e))
			{
				e.Consumed = true;
				return false;
			}
			if (!ProfilerOverlay.TryConsumeGameMouseEvent(e, isDown: true))
			{
				return true;
			}

			e.Consumed = true;
			return false;
		}
	}

	[HarmonyPatch(typeof(KInputHandler), nameof(KInputHandler.HandleKeyUp))]
	internal static class ProfilerInputKeyUpPatch
	{
		[HarmonyPriority(Priority.First)]
		private static bool Prefix(KButtonEvent e)
		{
			if (!ProfilerOverlay.TryConsumeGameMouseEvent(e, isDown: false))
			{
				return true;
			}

			e.Consumed = true;
			return false;
		}
	}

	[HarmonyPatch(typeof(PointerInputModule), "ProcessDrag")]
	internal static class ProfilerEventSystemDragPatch
	{
		[HarmonyPriority(Priority.First)]
		private static bool Prefix(PointerEventData pointerEvent)
		{
			return pointerEvent == null || !ProfilerOverlay.IsPhysicalScreenPointOverVisibleWindow(pointerEvent.pressPosition);
		}
	}
}
