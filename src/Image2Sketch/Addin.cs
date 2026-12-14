using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swpublished;
using SolidWorks.Interop.swconst;

namespace Image2Sketch
{
    [ComVisible(true)]
    [Guid("D71F88F4-8F19-4D52-AC38-5A4E2D6D8B31")]
    [ProgId("Image2Sketch.SwAddin")]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    
    public class Addin : ISwAddin
    {
        private const int CommandGroupId = 27041;
        private ISldWorks _swApp;
        private ICommandManager _commandManager;

        public bool ConnectToSW(object ThisSW, int Cookie)
        {
            try
            {
                _swApp = (ISldWorks)ThisSW;
                if (!_swApp.SetAddinCallbackInfo2(0, this, Cookie))
                    throw new InvalidOperationException("SOLIDWORKS 未能注册 Image2Sketch 回调函数。");
                _commandManager = _swApp.GetCommandManager(Cookie);
                AddCommandManager();
                return true;
            }
            catch
            {
                RemoveCommandManager();
                _swApp = null;
                _commandManager = null;
                return false;
            }
        }

        public bool DisconnectFromSW()
        {
            RemoveCommandManager();
            _commandManager = null;
            _swApp = null;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return true;
        }

        private void AddCommandManager()
        {
            if (_commandManager == null)
                throw new InvalidOperationException("无法获取 SOLIDWORKS CommandManager。");

            int errors = 0;
            CommandGroup group = _commandManager.CreateCommandGroup2(
                CommandGroupId,
                "Image2Sketch",
                "将 Logo、卡通图案和普通图片转换为可编辑闭合草图",
                "Image2Sketch 图片转草图",
                -1,
                false,
                ref errors);

            if (group == null)
                throw new InvalidOperationException("创建 Image2Sketch 命令组失败，错误代码：" + errors);

            string baseDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string smallIcon = Path.Combine(baseDirectory, "Assets", "Image2SketchSmall.bmp");
            string largeIcon = Path.Combine(baseDirectory, "Assets", "Image2SketchLarge.bmp");
            if (File.Exists(smallIcon)) group.SmallIconList = smallIcon;
            if (File.Exists(largeIcon)) group.LargeIconList = largeIcon;

            group.HasMenu = true;
            group.HasToolbar = true;
            group.AddCommandItem2(
                "图片转草图…",
                -1,
                "从图片中提取闭合轮廓，并直接在当前零件中创建草图",
                "Image2Sketch 图片转草图",
                0,
                "OpenImage2Sketch",
                "EnableOpenImage2Sketch",
                0,
                (int)(swCommandItemType_e.swMenuItem | swCommandItemType_e.swToolbarItem));
            if (!group.Activate()) throw new InvalidOperationException("工具栏激活失败");
        }

        private void RemoveCommandManager()
        {
            try
            {
                if (_commandManager != null)
                    _commandManager.RemoveCommandGroup2(CommandGroupId, true);
            }
            catch { /* Ignore UI cleanup errors during SOLIDWORKS shutdown. */ }
        }

        // SOLIDWORKS command callback.
        public void OpenImage2Sketch()
        {
            if (_swApp == null)
                return;

            IModelDoc2 model = _swApp.ActiveDoc as IModelDoc2;
            if (model == null || model.GetType() != (int)swDocumentTypes_e.swDocPART)
            {
                _swApp.SendMsgToUser2(
                    "Image2Sketch 第一版仅支持零件（SLDPRT）。请先打开或新建一个零件。",
                    (int)swMessageBoxIcon_e.swMbInformation,
                    (int)swMessageBoxBtn_e.swMbOk);
                return;
            }

            using (PluginForm form = new PluginForm(_swApp, model))
            {
                form.ShowDialog();
            }
        }

        // 1 = enabled, 0 = disabled.
        public int EnableOpenImage2Sketch()
        {
            if (_swApp == null)
                return 0;

            IModelDoc2 model = _swApp.ActiveDoc as IModelDoc2;
            return model != null && model.GetType() == (int)swDocumentTypes_e.swDocPART ? 1 : 0;
        }

        #region COM registration
        [ComRegisterFunction]
        public static void RegisterFunction(Type type)
        {
            string guid = "{" + type.GUID.ToString().ToUpperInvariant() + "}";
            string addinKeyPath = @"SOFTWARE\SolidWorks\Addins\" + guid;
            string startupKeyPath = @"Software\SolidWorks\AddInsStartup\" + guid;

            using (RegistryKey addinKey = Registry.LocalMachine.CreateSubKey(addinKeyPath))
            {
                if (addinKey != null)
                {
                    addinKey.SetValue(null, 0, RegistryValueKind.DWord);
                    addinKey.SetValue("Title", "Image2Sketch");
                    addinKey.SetValue("Description", "从普通图片提取闭合轮廓，并在 SOLIDWORKS 中生成可编辑草图。");
                }
            }

            using (RegistryKey startupKey = Registry.CurrentUser.CreateSubKey(startupKeyPath))
            {
                if (startupKey != null)
                    startupKey.SetValue(null, 1, RegistryValueKind.DWord);
            }
        }

        [ComUnregisterFunction]
        public static void UnregisterFunction(Type type)
        {
            string guid = "{" + type.GUID.ToString().ToUpperInvariant() + "}";
            try { Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\SolidWorks\Addins\" + guid, false); }
            catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\SolidWorks\AddInsStartup\" + guid, false); }
            catch { }
        }
        #endregion
    }
}


