// Copyright (c) Files Community
// Licensed under the MIT License.

using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Files.InteractionTests.Helper
{
	public static class TestHelper
	{
		private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
		private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(200);

		private static readonly Dictionary<string, string> Strings = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Resources.resw"))
			.Root.Elements("data").ToDictionary(item => item.Attribute("name").Value, item => item.Element("value").Value);

		public static string Label(string key) => Strings[key];

		public static readonly string TestDataRootPath = Path.Combine(Path.GetTempPath(), $"Files.InteractionTests-{Guid.NewGuid():N}");

		// WinUI flyouts can have their own top-level window. Search only the launched process.
		private static AutomationElement Find(Func<ConditionFactory, ConditionBase> condition)
			=> SessionManager.Windows.Select(window => window.FindFirstDescendant(condition)).FirstOrDefault(element => element != null);

		private static AutomationElement WaitFor(Func<AutomationElement> find, string description)
			=> Retry.WhileNull(find, Timeout, Interval, throwOnTimeout: true, ignoreException: true, timeoutMessage: description).Result;

		// The native system menu remains visible to UIA after WinUI closes its flyout.
		public static List<AutomationElement> GetElementsOfType(ControlType type)
			=> SessionManager.Windows.SelectMany(window => window.FindAllDescendants(cf => cf.ByControlType(type)))
				.Where(element => type != ControlType.MenuItem || element.Properties.FrameworkId.ValueOrDefault == "XAML").ToList();

		public static List<AutomationElement> GetElementsOfTypeWithContent(ControlType type, string content)
		{
			bool Matches(AutomationElement element) => element.Properties.Name.ValueOrDefault?.Contains(content, StringComparison.OrdinalIgnoreCase) == true;

			return GetElementsOfType(type).Where(item => Matches(item) ||
				item.FindAllDescendants(cf => cf.ByControlType(ControlType.Text)).Any(Matches)).ToList();
		}

		public static AutomationElement GetElementById(string id)
			=> WaitFor(() => Find(cf => cf.ByAutomationId(id)), $"Waiting for automation ID '{id}'.");

		public static AutomationElement GetElementByName(string name)
			=> WaitFor(() => Find(cf => cf.ByName(name)), $"Waiting for name '{name}'.");

		public static void WaitForElementByName(string name) => GetElementByName(name);

		public static bool ElementExistsByName(string name, int timeoutMs)
			=> Retry.WhileNull(() => Find(cf => cf.ByName(name)), TimeSpan.FromMilliseconds(timeoutMs), Interval,
				throwOnTimeout: false, ignoreException: true).Success;

		public static void InvokeNewItem(string id)
		{
			Retry.WhileFalse(() =>
			{
				if (Find(cf => cf.ByAutomationId(id)) == null)
					InvokeButtonById("InnerNavigationToolbarNewButton");

				return Retry.WhileNull(() => Find(cf => cf.ByAutomationId(id)), TimeSpan.FromSeconds(2), Interval,
					throwOnTimeout: false, ignoreException: true).Success;
			}, Timeout, throwOnTimeout: true, timeoutMessage: $"Waiting for '{id}' on the New flyout.");

			var item = GetElementById(id);
			if (item.Patterns.Invoke.IsSupported)
				item.Patterns.Invoke.Pattern.Invoke();
			else
				item.Click();
		}

		public static void InvokeButtonById(string id)
			=> Click(() => Find(cf => cf.ByAutomationId(id)), id);

		public static void InvokeButtonByName(string name)
			=> Click(() => Find(cf => cf.ByName(name)), name);

		private static void Click(Func<AutomationElement> find, string description)
		{
			var target = WaitFor(() =>
			{
				var element = find();
				return element is { IsEnabled: true, IsOffscreen: false } && element.TryGetClickablePoint(out _) ? element : null;
			}, $"Waiting for '{description}' to become clickable.");

			if (target.ControlType == ControlType.Button && target.Patterns.Invoke.IsSupported)
				target.Patterns.Invoke.Pattern.Invoke();
			else
				target.Click();
		}

		public static void InvokeDialogPrimaryButton(string fallbackButtonName)
			=> Click(() => Find(cf => cf.ByAutomationId("PrimaryButton")) ?? Find(cf => cf.ByName(fallbackButtonName)), fallbackButtonName);

		public static void WaitUntilElementGoneById(string id)
			=> Retry.WhileTrue(() => Find(cf => cf.ByAutomationId(id)) != null, Timeout, Interval,
				throwOnTimeout: true, ignoreException: true, timeoutMessage: $"Waiting for ID '{id}' to disappear.");

		public static void WaitUntilElementGoneByName(string name)
			=> Retry.WhileTrue(() => Find(cf => cf.ByName(name)) != null, Timeout, Interval,
				throwOnTimeout: true, ignoreException: true, timeoutMessage: $"Waiting for '{name}' to disappear.");

		public static void SetTextById(string id, string text)
		{
			Retry.WhileFalse(() =>
			{
				var element = Find(cf => cf.ByAutomationId(id));
				if (element is not { IsEnabled: true, IsOffscreen: false })
					return false;

				var box = element.AsTextBox();
				box.Focus();
				box.Text = text;
				return box.Text == text;
			}, Timeout, Interval, throwOnTimeout: true, ignoreException: true,
				timeoutMessage: $"Waiting for '{id}' to accept text.");
		}

		public static void NavigateToPath(string path)
		{
			bool AtDestination() => string.Equals(Find(cf => cf.ByAutomationId("CurrentPathGet"))?.AsTextBox().Text.TrimEnd('\\'),
				path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

			if (AtDestination())
				return;

			Retry.WhileFalse(() =>
			{
				SessionManager.Session.Focus();
				Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_L);
				SetTextById("PART_TextBox", path);
				Keyboard.Type(VirtualKeyShort.RETURN);
				return Retry.WhileFalse(AtDestination, TimeSpan.FromSeconds(3), Interval,
					throwOnTimeout: false, ignoreException: true).Success;
			}, TimeSpan.FromSeconds(20), throwOnTimeout: true, timeoutMessage: $"Waiting for navigation to '{path}'.");
		}

		public static AutomationElement GetFirstWidgetCard()
			=> WaitFor(() => GetWidgetCard(text => !string.IsNullOrEmpty(text)), "Waiting for a Home widget card.");

		public static AutomationElement GetWidgetCardByName(string content)
			=> GetWidgetCard(text => text.Contains(content, StringComparison.OrdinalIgnoreCase));

		private static AutomationElement GetWidgetCard(Func<string, bool> matches)
			=> GetElementsOfType(ControlType.Button).FirstOrDefault(element =>
				element.BoundingRectangle is { Width: >= 100 and <= 400, Height: >= 60 and <= 220 } && matches(element.Properties.Name.ValueOrDefault ?? string.Empty));

		public static void ContextClickElementByName(string name)
		{
			var target = WaitFor(() =>
			{
				var item = Find(cf => cf.ByName(name));
				return item != null && !item.IsOffscreen && !item.BoundingRectangle.IsEmpty ? item : null;
			}, $"Waiting to right-click '{name}'.");

			// A provider may report a clickable point outside the row on a scaled display.
			var bounds = target.BoundingRectangle;
			Mouse.Click(target.TryGetClickablePoint(out var point) && bounds.Contains(point) ? point : bounds.Center(), MouseButton.Right);
		}

		public static void ContextClickElementById(string id) => ContextClickElement(GetElementById(id));

		public static void ContextClickElement(AutomationElement element) => element.RightClick();

		public static void SendEscKey() => Keyboard.Type(VirtualKeyShort.ESCAPE);

		public static void CloseMenu()
		{
			// Escape dismisses one flyout level at a time.
			int count = GetElementsOfType(ControlType.MenuItem).Count;
			while (count > 0)
			{
				SendEscKey();
				count = Retry.While(() => GetElementsOfType(ControlType.MenuItem).Count, remaining => remaining >= count,
					TimeSpan.FromSeconds(2), throwOnTimeout: true, ignoreException: true,
					timeoutMessage: "Waiting for the context menu to close.").Result;
			}
		}

		public static bool IsLeafMenuItem(string name)
			=> Find(cf => cf.ByName(name))?.Patterns.ExpandCollapse.IsSupported == false;

		public static bool IsMenuItemExpanded(string name)
			=> Find(cf => cf.ByName(name))?.Patterns.ExpandCollapse.PatternOrDefault?.ExpandCollapseState.Value == ExpandCollapseState.Expanded;

		public static string DescribeVisibleMenuItems()
			=> string.Join(", ", GetElementsOfType(ControlType.MenuItem).Select(item => item.Name));
	}
}
