// Copyright (c) Files Community
// Licensed under the MIT License.

using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using System;
using System.IO;

[assembly: DoNotParallelize]

namespace Files.InteractionTests
{
	[TestClass]
	public sealed class SessionManager
	{
		private static Application _app;
		private static UIA3Automation _automation;

		public static Window Session { get; private set; }

		internal static AutomationElement[] Windows =>
			_automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(_app.ProcessId));

		[AssemblyInitialize]
		public static void CreateSession(TestContext _)
		{
			var appId = Environment.GetEnvironmentVariable("FILES_TEST_AUMID");
			if (string.IsNullOrWhiteSpace(appId) || !appId.StartsWith("FilesDev_", StringComparison.OrdinalIgnoreCase))
				throw new InvalidOperationException("Set FILES_TEST_AUMID to the FilesDev AUMID returned by winapp run --no-launch --json.");

			Directory.CreateDirectory(TestHelper.TestDataRootPath);
			_automation = new UIA3Automation();
			_app = Application.LaunchStoreApp(appId);

			Session = Retry.WhileNull(() =>
			{
				foreach (var window in _app.GetAllTopLevelWindows(_automation))
				{
					var accept = window.FindFirstDescendant(cf => cf.ByName("Accept"));
					if (accept != null && (window.Name == "Disclaimer" || window.FindFirstDescendant(cf => cf.ByName("Disclaimer")) != null))
					{
						accept.AsButton().Invoke();
						return null;
					}

					if (window.FindFirstDescendant(cf => cf.ByAutomationId("TabBarAddNewTabButton")) != null)
						return window;
				}

				return null;
			}, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(300), throwOnTimeout: true,
				ignoreException: true, timeoutMessage: $"Waiting for the Files window ({appId}, PID {_app.ProcessId}).").Result;

			Session.SetForeground();
			Session.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
			AxeHelper.InitializeAxe(_app.ProcessId);
		}

		[AssemblyCleanup]
		public static void TestRunTearDown()
		{
			try
			{
				if (_app is { HasExited: false })
					_app.Close(killIfCloseFails: false);
			}
			finally
			{
				_automation?.Dispose();
				_app?.Dispose();
				if (Directory.Exists(TestHelper.TestDataRootPath))
					Retry.WhileException(() => Directory.Delete(TestHelper.TestDataRootPath, true),
						TimeSpan.FromSeconds(5), throwOnTimeout: true);
			}
		}
	}
}
