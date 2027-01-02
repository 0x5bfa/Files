// Copyright (c) Files Community
// Licensed under the MIT License.

using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using System;

namespace Files.InteractionTests.Tests
{
	[TestClass]
	public sealed class FolderTests
	{
		[TestCleanup]
		public void Cleanup()
		{
			// Navigate back home
			TestHelper.InvokeButtonById(TestHelper.Label("Home"));
		}

		[TestMethod]
		public void TestFolders()
		{
			var id = System.DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
			var initialFolderName = $"IT New Folder {id}";
			var renamedFolderName = $"IT Renamed Folder {id}";

			NavigationTest();

			CreateFolderTest(initialFolderName);

			RenameFolderTest(initialFolderName, renamedFolderName);

			CopyPasteFolderTest(renamedFolderName);

			DeleteFolderTest(renamedFolderName);
		}

		/// <summary>
		/// Tests folder navigation
		/// </summary>
		private void NavigationTest()
		{
			// Navigate to the test data folder; all items this test creates live there
			TestHelper.NavigateToPath(TestHelper.TestDataRootPath);
		}


		/// <summary>
		/// Tests folder creation and checks for accessibility issues along the way
		/// </summary>
		private void CreateFolderTest(string folderName)
		{
			// Click the "New" button on the toolbar; the flyout item finder retries until it loads
			TestHelper.InvokeNewItem("InnerNavigationToolbarNewFolderButton");

			// Type the folder name into the dialog text box; this also waits for the dialog to open
			TestHelper.SetTextById("CreateItemDialogNameTextBox", folderName);

			// Check for accessibility issues in the new folder prompt
			AxeHelper.AssertNoAccessibilityErrors();

			// Click the "Create" button to confirm and wait for the dialog to close
			TestHelper.InvokeDialogPrimaryButton(TestHelper.Label("Create"));
			TestHelper.WaitUntilElementGoneById("CreateItemDialogNameTextBox");

			// Verify the folder shows up in the file area without clicking it,
			// since a click here and the selection click that follows could
			// land close enough together to register as a double click
			TestHelper.WaitForElementByName(folderName);

			// Check for accessibility issues in the file area
			AxeHelper.AssertNoAccessibilityErrors();
		}

		/// <summary>
		/// Tests renaming a folder
		/// </summary>
		private void RenameFolderTest(string currentFolderName, string renamedFolderName)
		{
			// Select the folder to avoid invoking Rename with a stale selection.
			TestHelper.InvokeButtonByName(currentFolderName);

			// Click the "Rename" button on the toolbar
			TestHelper.InvokeButtonById("InnerNavigationToolbarRenameButton");

			// Type the new name into the inline text box and commit with Enter
			TestHelper.SetTextById("ItemNameTextBox", renamedFolderName);
			Keyboard.Type(VirtualKeyShort.RETURN);

			// Verify the rename completed; this also re-selects the folder for the next step
			TestHelper.InvokeButtonByName(renamedFolderName);
		}

		/// <summary>
		/// Tests copying and pasting a folder
		/// </summary>
		private void CopyPasteFolderTest(string folderName)
		{
			// Click the "copy" button on the toolbar
			TestHelper.InvokeButtonById("InnerNavigationToolbarCopyButton");
			TestHelper.InvokeButtonById("InnerNavigationToolbarPasteButton");

			// Wait for the pasted duplicate: a second item whose name contains the folder name
			// (the duplicate gets a localizable suffix, so the exact name is not predictable)
			Retry.WhileFalse(() => TestHelper.GetElementsOfTypeWithContent(ControlType.ListItem, folderName).Count >= 2,
				TimeSpan.FromSeconds(20), throwOnTimeout: true, ignoreException: true,
				timeoutMessage: $"The pasted copy of '{folderName}' did not appear.");
		}

		/// <summary>
		/// Tests deleting folders
		/// </summary>
		private void DeleteFolderTest(string renamedFolderName)
		{
			// Select the "Renamed Folder" folder and clicks the "delete" button on the toolbar
			TestHelper.InvokeButtonByName(renamedFolderName);
			TestHelper.InvokeButtonById("InnerNavigationToolbarDeleteButton");

			TestHelper.GetElementById("PrimaryButton");

			// Check for accessibility issues in the confirm delete prompt
			AxeHelper.AssertNoAccessibilityErrors();

			// Click the "Delete" button to confirm, then wait for the item to disappear
			TestHelper.InvokeDialogPrimaryButton(TestHelper.Label("Delete"));
			TestHelper.WaitUntilElementGoneByName(renamedFolderName);
		}
	}
}
