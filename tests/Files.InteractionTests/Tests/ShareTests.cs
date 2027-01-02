// Copyright (c) Files Community
// SPDX-License-Identifier: MPL-2.0

using FlaUI.Core.Tools;
using System;
using System.IO;
using Windows.Win32;

namespace Files.InteractionTests.Tests
{
	// The toolbar Share command drives ShareItemHelpers.ShareItemsAsync, which crashed under Native AOT.
	[TestClass]
	public sealed class ShareTests
	{
		private static readonly string testFolderName = $"IT ShareTests {DateTime.UtcNow:yyyyMMddHHmmssfff}";
		private static readonly string testFolderPath = Path.Combine(TestHelper.TestDataRootPath, testFolderName);

		[ClassCleanup]
		public static void ClassCleanup()
		{
			if (!Directory.Exists(testFolderPath))
				return;

			// Leave the folder before deleting it so the file area is not left on a dead path
			TestHelper.InvokeButtonById(TestHelper.Label("Home"));

			try
			{
				Directory.Delete(testFolderPath, true);
			}
			catch (IOException)
			{
				// The app can briefly keep a change-watcher handle on the folder right after navigating away
			}
		}

		[TestCleanup]
		public void Cleanup()
		{
			TestHelper.SendEscKey();
		}

		[TestMethod]
		public void TestShareFromToolbar()
		{
			var fileName = CreateTestFile();

			// Select the file so the toolbar's Share command becomes executable
			TestHelper.InvokeButtonByName(fileName);
			TestHelper.InvokeButtonById("InnerNavigationToolbarShareButton");

			CloseShareSheet(fileName);

			Assert.IsTrue(TestHelper.ElementExistsByName(fileName, 10000),
				"Files crashed or stopped responding after invoking Share.");
		}

		private static string CreateTestFile()
		{
			Directory.CreateDirectory(testFolderPath);
			TestHelper.NavigateToPath(testFolderPath);

			var fileName = $"Share {DateTime.UtcNow:yyyyMMddHHmmssfff}.txt";

			TestHelper.InvokeNewItem("File");
			TestHelper.SetTextById("CreateItemDialogNameTextBox", fileName);
			TestHelper.InvokeDialogPrimaryButton(TestHelper.Label("Create"));

			// Wait for the dialog to fully close before touching the new item (its name matches the text box)
			TestHelper.WaitUntilElementGoneById("CreateItemDialogNameTextBox");
			TestHelper.WaitForElementByName(fileName);

			return fileName;
		}

		private static void CloseShareSheet(string fileName)
		{
			// The share sheet runs outside Files. Verify the selected file before closing it.
			var automation = SessionManager.Session.Automation;
			var sheet = Retry.WhileNull(() =>
			{
				var hwnd = PInvoke.GetForegroundWindow();
				if (hwnd.IsNull)
					return null;

				var window = automation.FromHandle(hwnd);
				if (window.Properties.ProcessId.Value == SessionManager.Session.Properties.ProcessId.Value)
					return null;

				var file = window.FindFirstDescendant(cf => cf.ByName(Path.GetFileNameWithoutExtension(fileName),
					FlaUI.Core.Definitions.PropertyConditionFlags.MatchSubstring));
				return file != null && hwnd == PInvoke.GetForegroundWindow() ? window : null;
			}, TimeSpan.FromSeconds(10), throwOnTimeout: true, ignoreException: true,
				timeoutMessage: $"Waiting for the share sheet for '{fileName}'.").Result;

			var handle = PInvoke.GetForegroundWindow();
			Assert.AreEqual(sheet.Properties.NativeWindowHandle.Value, (nint)handle);
			Assert.IsTrue(PInvoke.PostMessage(handle, PInvoke.WM_CLOSE, default, default));
			Retry.WhileTrue(() => PInvoke.IsWindow(handle) && handle == PInvoke.GetForegroundWindow(),
				TimeSpan.FromSeconds(10), throwOnTimeout: true, timeoutMessage: "Waiting for the share sheet to close.");
		}
	}
}
