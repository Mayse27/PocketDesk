// PocketDesk · 轻量 UI Automation Provider：按需向读屏软件和外部 agent（如 codex）暴露分区与图标树
// 采用 pull 模型：平时不轮询、不常驻 worker，只有客户端查询 UIA 树时才生成条目信息。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Provider;

namespace PocketDesk
{
    internal sealed class UiaItemInfo
    {
        public readonly string Name;
        public readonly Rectangle Bounds;
        public UiaItemInfo(string name, Rectangle bounds) { Name = name; Bounds = bounds; }
    }

    internal sealed class FenceUiaProvider : IRawElementProviderFragmentRoot
    {
        private readonly IntPtr hwnd;
        private readonly FenceForm form;

        public FenceUiaProvider(IntPtr hwnd, FenceForm form)
        {
            this.hwnd = hwnd;
            this.form = form;
        }

        public ProviderOptions ProviderOptions { get { return ProviderOptions.ServerSideProvider; } }

        public IRawElementProviderSimple HostRawElementProvider
        {
            get { return AutomationInteropProvider.HostProviderFromHandle(hwnd); }
        }

        public object GetPatternProvider(int patternId) { return null; }

        public object GetPropertyValue(int propertyId)
        {
            if (propertyId == AutomationElementIdentifiers.NameProperty.Id)
                return "PocketDesk 分区：" + (form.Data != null ? form.Data.Title : "");
            if (propertyId == AutomationElementIdentifiers.ControlTypeProperty.Id)
                return ControlType.Pane.Id;
            if (propertyId == AutomationElementIdentifiers.ClassNameProperty.Id)
                return "PocketDesk.Fence";
            if (propertyId == AutomationElementIdentifiers.AutomationIdProperty.Id)
                return "Fence_" + (form.Data != null ? form.Data.Id : "");
            if (propertyId == AutomationElementIdentifiers.IsEnabledProperty.Id)
                return true;
            if (propertyId == AutomationElementIdentifiers.IsOffscreenProperty.Id)
                return !form.Visible;
            if (propertyId == AutomationElementIdentifiers.BoundingRectangleProperty.Id)
                return new RectangleF(form.Bounds.X, form.Bounds.Y, form.Bounds.Width, form.Bounds.Height);
            if (propertyId == AutomationElementIdentifiers.HelpTextProperty.Id)
            {
                int total = form.Data != null && form.Data.Items != null ? form.Data.Items.Count : 0;
                return "含 " + total + " 个图标";
            }
            if (propertyId == AutomationElementIdentifiers.LocalizedControlTypeProperty.Id)
                return "桌面分区";
            return null;
        }

        public int[] GetRuntimeId()
        {
            return new int[] { AutomationInteropProvider.AppendRuntimeId, unchecked((int)(long)hwnd) };
        }

        public System.Windows.Rect BoundingRectangle
        {
            get
            {
                Rectangle b = form.Bounds;
                return new System.Windows.Rect(b.X, b.Y, b.Width, b.Height);
            }
        }

        public IRawElementProviderSimple[] GetEmbeddedFragmentRoots() { return null; }
        public void SetFocus() { }

        public IRawElementProviderFragmentRoot FragmentRoot { get { return this; } }

        public IRawElementProviderFragment Navigate(NavigateDirection direction)
        {
            if (direction == NavigateDirection.FirstChild || direction == NavigateDirection.LastChild)
            {
                List<UiaItemInfo> items = form.UiaItems();
                if (items.Count == 0) return null;
                int idx = direction == NavigateDirection.FirstChild ? 0 : items.Count - 1;
                return new FenceItemUiaProvider(this, hwnd, items, idx);
            }
            return null; // 顶层窗口：没有父节点和兄弟节点
        }

        public IRawElementProviderFragment ElementProviderFromPoint(double x, double y)
        {
            List<UiaItemInfo> items = form.UiaItems();
            System.Drawing.Point pt = new System.Drawing.Point((int)Math.Round(x), (int)Math.Round(y));
            for (int i = 0; i < items.Count; i++)
                if (items[i].Bounds.Contains(pt)) return new FenceItemUiaProvider(this, hwnd, items, i);
            return this;
        }

        public IRawElementProviderFragment GetFocus() { return this; }
    }

    internal sealed class FenceItemUiaProvider : IRawElementProviderFragment
    {
        private readonly FenceUiaProvider root;
        private readonly IntPtr hwnd;
        private readonly List<UiaItemInfo> items;
        private readonly int index;

        public FenceItemUiaProvider(FenceUiaProvider root, IntPtr hwnd, List<UiaItemInfo> items, int index)
        {
            this.root = root;
            this.hwnd = hwnd;
            this.items = items;
            this.index = index;
        }

        public ProviderOptions ProviderOptions { get { return ProviderOptions.ServerSideProvider; } }

        public IRawElementProviderSimple HostRawElementProvider { get { return null; } }

        public object GetPatternProvider(int patternId) { return null; }

        public object GetPropertyValue(int propertyId)
        {
            UiaItemInfo it = items[index];
            if (propertyId == AutomationElementIdentifiers.NameProperty.Id) return it.Name;
            if (propertyId == AutomationElementIdentifiers.ControlTypeProperty.Id) return ControlType.ListItem.Id;
            if (propertyId == AutomationElementIdentifiers.LocalizedControlTypeProperty.Id) return "图标";
            if (propertyId == AutomationElementIdentifiers.BoundingRectangleProperty.Id)
                return new RectangleF(it.Bounds.X, it.Bounds.Y, it.Bounds.Width, it.Bounds.Height);
            if (propertyId == AutomationElementIdentifiers.IsEnabledProperty.Id) return true;
            if (propertyId == AutomationElementIdentifiers.IsOffscreenProperty.Id) return false;
            return null;
        }

        public int[] GetRuntimeId()
        {
            return new int[] { AutomationInteropProvider.AppendRuntimeId, unchecked((int)(long)hwnd), index + 1 };
        }

        public System.Windows.Rect BoundingRectangle
        {
            get
            {
                Rectangle b = items[index].Bounds;
                return new System.Windows.Rect(b.X, b.Y, b.Width, b.Height);
            }
        }

        public IRawElementProviderSimple[] GetEmbeddedFragmentRoots() { return null; }
        public void SetFocus() { }

        public IRawElementProviderFragmentRoot FragmentRoot { get { return root; } }

        public IRawElementProviderFragment Navigate(NavigateDirection direction)
        {
            if (direction == NavigateDirection.Parent) return root;
            if (direction == NavigateDirection.NextSibling && index + 1 < items.Count)
                return new FenceItemUiaProvider(root, hwnd, items, index + 1);
            if (direction == NavigateDirection.PreviousSibling && index > 0)
                return new FenceItemUiaProvider(root, hwnd, items, index - 1);
            return null;
        }
    }
}
