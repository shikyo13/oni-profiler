using System;
using System.Reflection;

namespace OniProfiler.Reporting
{
	internal static class ControlledValidationBridge
	{
		private const string WorkloadTypeName = "ProfilerValidationLoad.Runtime.ProfilerValidationLoadComponent";

		private static MethodInfo setActiveMethod;

		private static Type resolvedWorkloadType;

		internal static bool IsActive
		{
			get
			{
				try
				{
					Type workloadType = resolvedWorkloadType ?? ResolveWorkloadType();
					PropertyInfo property = workloadType?.GetProperty("IsActive", BindingFlags.Static | BindingFlags.Public);
					return property != null && property.GetValue(null, null) is bool active && active;
				}
				catch
				{
					return false;
				}
			}
		}

		internal static bool SetActive(bool active, out string error)
		{
			error = null;
			try
			{
				MethodInfo method = setActiveMethod ?? ResolveSetActiveMethod();
				if (method == null)
				{
					error = "enable the OniProfiler Validation Load dev mod before launching the game";
					return false;
				}

				object result = method.Invoke(null, new object[1] { active });
				if (result is bool succeeded && succeeded)
				{
					return true;
				}

				PropertyInfo errorProperty = method.DeclaringType?.GetProperty("LastActivationError", BindingFlags.Static | BindingFlags.Public);
				error = errorProperty?.GetValue(null, null) as string;
				if (string.IsNullOrEmpty(error))
				{
					error = "the validation component could not change activation state";
				}
				return false;
			}
			catch (Exception ex)
			{
				error = (ex is TargetInvocationException invocationException && invocationException.InnerException != null) ? invocationException.InnerException.Message : ex.Message;
				return false;
			}
		}

		private static MethodInfo ResolveSetActiveMethod()
		{
			Type workloadType = ResolveWorkloadType();
			setActiveMethod = workloadType?.GetMethod("SetValidationActive", BindingFlags.Static | BindingFlags.Public);
			return setActiveMethod;
		}

		private static Type ResolveWorkloadType()
		{
			if (resolvedWorkloadType != null)
			{
				return resolvedWorkloadType;
			}
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int i = 0; i < assemblies.Length; i++)
			{
				if (assemblies[i].GetName().Name != "ProfilerValidationLoad")
				{
					continue;
				}

				resolvedWorkloadType = assemblies[i].GetType(WorkloadTypeName, throwOnError: false);
				break;
			}
			return resolvedWorkloadType;
		}
	}
}
