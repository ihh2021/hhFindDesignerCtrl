using EnvDTE;
using Microsoft.VisualStudio.Shell;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace hhFindDesignerCtrl
{
    internal static class hhFindCrtlService
    {


        /// <summary>
        /// 在当前活动文档对应的设计器表面，按名称选中一个组件（替换当前选中项）。
        /// </summary>
        /// <param name="controlName">设计时名称，与属性窗口中的 Name 一致；匹配不区分大小写。</param>
        /// <param name="message">操作结果说明：失败时为原因，成功时为提示文案。</param>
        /// <returns>若成功选中则为 <c>true</c>；否则为 <c>false</c>。</returns>
        /// <remarks>
        /// 必须在 UI 线程调用。当前窗口须为 WinForms 设计视图（例如文档标题含“[设计]”）。
        /// </remarks>
        public static bool TrySelectByName(string controlName, out string message)
        {
            // EnvDTE 与窗口对象须在主 UI 线程访问。
            ThreadHelper.ThrowIfNotOnUIThread();
            message = string.Empty;

            // 全局 DTE 与当前编辑中的文档（通常为打开的窗体/用户控件文件）。
            DTE dte = Package.GetGlobalService(typeof(DTE)) as DTE;
            Document doc = dte?.ActiveDocument;
            if (doc == null)
            {
                message = "No active document.";
                return false;
            }

            // 从设计器窗口解析出 VS 暴露的设计器根对象，再得到 IDesignerHost。
            object designerObj = TryGetDesignerObject(dte, doc);

            var host = ExtractDesignerHost(designerObj);
            if (host == null)
            {
                message = "Current window is not a WinForms designer.";
                return false;
            }

            // 在设计时组件容器中按名称查找目标控件/组件。
            IComponent component = FindComponentByName(host, controlName);
            if (component == null)
            {
                message = $"Control '{controlName}' not found.";
                return false;
            }

            // 设计器选中状态由 ISelectionService 维护；Replace 表示替换当前选中项而非追加。
            var selectionService = host.GetService(typeof(ISelectionService)) as ISelectionService;
            if (selectionService == null)
            {
                message = "Cannot access designer selection service.";
                return false;
            }

            selectionService.SetSelectedComponents(new[] { component }, SelectionTypes.Replace);
            message = $"Selected: {controlName}";
            return true;
        }

        /// <summary>
        /// 从 EnvDTE 解析设计器宿主对象。优先使用 <see cref="Document.ActiveWindow"/> 对应 <see cref="Window.Object"/>，
        /// 因 WinForms 通常在此暴露设计器；<c>Document.Object("Designer")</c> 在多数情况下为 null。
        /// </summary>
        private static object TryGetDesignerObject(DTE dte, Document doc)
        {
            // COM/自动化调用可能抛错；吞掉异常并当作“未取得对象”处理。
            object TryObject(Func<object> getObject)
            {
                try
                {
                    return getObject();
                }
                catch
                {
                    return null;
                }
            }

            // 设计视图下，文档的活动窗口即设计器表面；其 Object 常为实现 IDesignerHost 或可提供该服务的包装。
            object fromDocWindow = TryObject(() => doc.ActiveWindow?.Object);
            if (fromDocWindow != null)
            {
                return fromDocWindow;
            }

            // 若焦点与 ActiveDocument 不完全一致，再尝试 IDE 全局活动窗口（须属于同一文件）。
            Window active = TryObject(() => dte.ActiveWindow) as Window;
            var activeDoc = TryObject(() => active?.Document) as Document;
            if (active != null && activeDoc != null
                && string.Equals(activeDoc.FullName, doc.FullName, StringComparison.OrdinalIgnoreCase))
            {
                object fromActiveWindow = TryObject(() => active.Object);
                if (fromActiveWindow != null)
                {
                    return fromActiveWindow;
                }
            }

            // 最后尝试 Document 的“Designer”自动化入口（部分项目类型上可能始终为 null）。
            return TryObject(() => doc.Object("Designer"));
        }

        /// <summary>
        /// 将窗口返回的 COM/托管对象转为 <see cref="IDesignerHost"/>（直接实现或通过 <see cref="IServiceProvider"/>）。
        /// </summary>
        private static IDesignerHost ExtractDesignerHost(object designerObj)
        {
            // 部分版本下 Window.Object 直接即为 IDesignerHost。
            if (designerObj is IDesignerHost directHost)
            {
                return directHost;
            }

            // 否则从包装对象的服务容器中解析宿主（与组件设计器架构一致）。
            if (designerObj is IServiceProvider provider)
            {
                return provider.GetService(typeof(IDesignerHost)) as IDesignerHost;
            }

            return null;
        }

        /// <summary>
        /// 在设计器容器的组件中按名称查找：先 <see cref="ISite.Name"/>，再回退到类型描述符上的 Name 属性。
        /// </summary>
        private static IComponent FindComponentByName(IDesignerHost host, string controlName)
        {
            StringComparer comparer = StringComparer.OrdinalIgnoreCase;

            // 首选设计时站点名称（与属性窗口 Name、代码中字段名通常一致）。
            foreach (IComponent c in host.Container.Components)
            {
                if (c?.Site?.Name != null && comparer.Equals(c.Site.Name, controlName))
                {
                    return c;
                }
            }

            // 兼容 Site.Name 不可用或与显示名不一致时，用类型描述符读取 Name 属性值比对。
            foreach (IComponent c in host.Container.Components)
            {
                if (c == null)
                {
                    continue;
                }

                PropertyDescriptor nameProp = TypeDescriptor.GetProperties(c)["Name"];
                if (nameProp == null)
                {
                    continue;
                }

                object value = nameProp.GetValue(c);
                if (value is string s && comparer.Equals(s, controlName))
                {
                    return c;
                }
            }

            return null;
        }
    }
}
