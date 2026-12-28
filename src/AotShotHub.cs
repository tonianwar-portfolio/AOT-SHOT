using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using AdWin = Autodesk.Windows;

namespace AotShotHub
{
    public class AlwaysAvailable : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories)
        {
            return true;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class SelectDrainageSectorCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            App.ToggleSector("DRAINAGE");
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class SelectFireSectorCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            App.ToggleSector("FIRE PROTECTION");
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class SelectGasSectorCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            App.ToggleSector("GAS");
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class SelectDraftingSectorCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            App.ToggleSector("DRAFTING");
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class SelectLiveClashSectorCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            App.ToggleSector("LIVE CLASH");
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class ToggleLiveClashProxyCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var inner = new RevitLiveClash.Addin.Commands.ToggleLiveClashCommand();
            Result res = inner.Execute(commandData, ref message, elements);
            App.SyncLiveClashButton();
            return res;
        }
    }

    public class App : IExternalApplication
    {
        private AotShot.App _aotApp;
        private RevitLiveClash.Addin.App _clashApp;

        private static readonly Dictionary<string, RibbonPanel> SectorPanels =
            new Dictionary<string, RibbonPanel>(StringComparer.OrdinalIgnoreCase);

        private static string _activeSector = null;
        private static PushButton _origLiveClashBtn = null;
        private static PushButton _hubLiveClashBtn = null;
        private static string _lastLiveText = null;

        private sealed class ButtonMeta
        {
            public string Text;
            public string AssemblyName;
            public string ClassName;
            public ImageSource Image;
            public ImageSource LargeImage;
            public ImageSource ToolTipImage;
            public string ToolTip;
            public string LongDescription;
        }

        public Result OnStartup(UIControlledApplication application)
        {
            _aotApp = new AotShot.App();
            _aotApp.OnStartup(application);

            _clashApp = new RevitLiveClash.Addin.App();
            try
            {
                _clashApp.OnStartup(application);
            }
            catch
            {
                // Ignore if DockablePane is already registered
            }

            var buttons = new Dictionary<string, ButtonMeta>(StringComparer.Ordinal);
            CollectButtonsFromTab(application, "AOT-SHOT", buttons);

            foreach (var tab in AdWin.ComponentManager.Ribbon.Tabs.ToList())
            {
                string title = tab.Title ?? string.Empty;
                if (title.IndexOf("Live Clash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    title.IndexOf("BIM Clash", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    CollectButtonsFromTab(application, title, buttons);
                    tab.IsVisible = false;
                    AdWin.ComponentManager.Ribbon.Tabs.Remove(tab);
                }
            }

            var aotTab = AdWin.ComponentManager.Ribbon.Tabs.FirstOrDefault(
                t => string.Equals(t.Title, "AOT-SHOT", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(t.Id, "AOT-SHOT", StringComparison.OrdinalIgnoreCase));

            if (aotTab != null)
            {
                aotTab.Panels.Clear();
            }

            string hubAsm = typeof(App).Assembly.Location;
            string aotAsm = typeof(AotShot.App).Assembly.Location;
            string clashAsm = typeof(RevitLiveClash.Addin.App).Assembly.Location;

            // Panel 1: Sector selector buttons (always visible)
            RibbonPanel sectorsPanel = application.CreateRibbonPanel("AOT-SHOT", "SECTORS");

            AddSectorButton(sectorsPanel, "DRAINAGE", typeof(SelectDrainageSectorCommand).FullName,
                hubAsm, buttons, "AotShot.Commands.DrainageRainCommand",
                "Show Drainage tools.");

            AddSectorButton(sectorsPanel, "FIRE PROTECTION", typeof(SelectFireSectorCommand).FullName,
                hubAsm, buttons, "AotShot.Commands.FireHydraulicsCommand",
                "Show Fire Protection tools.");

            AddSectorButton(sectorsPanel, "GAS", typeof(SelectGasSectorCommand).FullName,
                hubAsm, buttons, "AotShot.Commands.GasPipeSizingCommand",
                "Show Gas Sizing tools.");

            AddSectorButton(sectorsPanel, "DRAFTING", typeof(SelectDraftingSectorCommand).FullName,
                hubAsm, buttons, "AotShot.Commands.BloomCommand",
                "Show Drafting & MEP tools.");

            AddSectorButton(sectorsPanel, "LIVE CLASH", typeof(SelectLiveClashSectorCommand).FullName,
                hubAsm, buttons, "RevitLiveClash.Addin.Commands.ToggleLiveClashCommand",
                "Show Live Clash Detection tools.",
                CreateLiveClashSectorIcon(16),
                CreateLiveClashSectorIcon(32));

            // Sector content panels (horizontal in series, hidden until sector is clicked)
            CreateSectorPanel(application, "DRAINAGE", buttons, aotAsm, new[]
            {
                new Tuple<string, string>("AotShot.Commands.DrainageRainCommand", "Drainage &\nRain")
            });

            CreateSectorPanel(application, "FIRE PROTECTION", buttons, aotAsm, new[]
            {
                new Tuple<string, string>("AotShot.Commands.FireHydraulicsCommand", "Fire\nHydraulics")
            });

            CreateSectorPanel(application, "GAS", buttons, aotAsm, new[]
            {
                new Tuple<string, string>("AotShot.Commands.GasPipeSizingCommand", "Gas\nSizing")
            });

            CreateSectorPanel(application, "DRAFTING", buttons, aotAsm, new[]
            {
                new Tuple<string, string>("AotShot.Commands.BloomCommand", "Bloom"),
                new Tuple<string, string>("AotShot.Commands.ElbowUpCommand", "Elbow\nUp"),
                new Tuple<string, string>("AotShot.Commands.ElbowDownCommand", "Elbow\nDown"),
                new Tuple<string, string>("AotShot.Commands.ElbowDown45Command", "Elbow\nDown 45"),
                new Tuple<string, string>("AotShot.Commands.ElbowLeftCommand", "Elbow\nLeft"),
                new Tuple<string, string>("AotShot.Commands.ElbowRightCommand", "Elbow\nRight"),
                new Tuple<string, string>("AotShot.Commands.RotateFittingCommand", "Rotate\nFittings"),
                new Tuple<string, string>("AotShot.Commands.RotateFitting180Command", "Rotate\n180°"),
                new Tuple<string, string>("AotShot.Commands.DisconnectCommand", "Dis-\nconnect"),
                new Tuple<string, string>("AotShot.Commands.MoveConnectCommand", "Move\nConnect"),
                new Tuple<string, string>("AotShot.Commands.MoveConnectAlignCommand", "Mo-Co\nAlign"),
                new Tuple<string, string>("AotShot.Commands.Align3DCommand", "Align in\n3D"),
                new Tuple<string, string>("AotShot.Commands.AlignBranchCommand", "Align\nBranch"),
                new Tuple<string, string>("AotShot.Commands.FabMoveConnectAlignCommand", "Fab Mo-Co\nAlign"),
                new Tuple<string, string>("AotShot.Commands.FabMoveConnectCommand", "Fab Move\nConnect"),
                new Tuple<string, string>("AotShot.Commands.SectionFromMepCommand", "Section"),
                new Tuple<string, string>("AotShot.Commands.PrintManagerCommand", "Print\nManager"),
                new Tuple<string, string>("AotShot.Commands.CalloutAnnotationWsCommand", "Callout\nWS"),
                new Tuple<string, string>("AotShot.Commands.CalloutAnnotationDrCommand", "Callout\nDR"),
                new Tuple<string, string>("AotShot.Commands.AlignTextCommand", "Tag\nAlignment"),
                new Tuple<string, string>("AotShot.Commands.AlignDimensionCommand", "Align\nDim"),
                new Tuple<string, string>("AotShot.Commands.AboutCommand", "About")
            });

            // Live Clash panel with proxy toggle so icon + ON/OFF text stay in sync
            RibbonPanel livePanel = application.CreateRibbonPanel("AOT-SHOT", "LIVE CLASH");
            livePanel.Visible = false;
            SectorPanels["LIVE CLASH"] = livePanel;

            _hubLiveClashBtn = AddCommandButton(
                livePanel,
                "Hub_ToggleLiveClash",
                "Live Clash:\nOFF",
                hubAsm,
                typeof(ToggleLiveClashProxyCommand).FullName,
                buttons,
                "RevitLiveClash.Addin.Commands.ToggleLiveClashCommand");

            AddCommandButton(
                livePanel,
                "Hub_ShowClashPane",
                "Clash\nPanel",
                clashAsm,
                "RevitLiveClash.Addin.Commands.ShowClashPaneCommand",
                buttons,
                "RevitLiveClash.Addin.Commands.ShowClashPaneCommand");

            AddCommandButton(
                livePanel,
                "Hub_ExportClashPdf",
                "Export PDF\nReport",
                clashAsm,
                "RevitLiveClash.Addin.Commands.ExportClashPdfCommand",
                buttons,
                "RevitLiveClash.Addin.Commands.ExportClashPdfCommand");

            application.Idling += OnIdling;

            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            try { application.Idling -= OnIdling; } catch { }
            try { if (_clashApp != null) _clashApp.OnShutdown(application); } catch { }
            try { if (_aotApp != null) _aotApp.OnShutdown(application); } catch { }
            return Result.Succeeded;
        }

        private static void OnIdling(object sender, Autodesk.Revit.UI.Events.IdlingEventArgs e)
        {
            SyncLiveClashButton();
        }

        public static void ToggleSector(string sectorName)
        {
            if (string.Equals(_activeSector, sectorName, StringComparison.OrdinalIgnoreCase))
            {
                _activeSector = null;
            }
            else
            {
                _activeSector = sectorName;
            }

            foreach (var kvp in SectorPanels)
            {
                bool show = _activeSector != null &&
                            string.Equals(kvp.Key, _activeSector, StringComparison.OrdinalIgnoreCase);
                kvp.Value.Visible = show;
            }
        }

        public static void SyncLiveClashButton()
        {
            if (_origLiveClashBtn == null || _hubLiveClashBtn == null) return;
            try
            {
                string origText = _origLiveClashBtn.ItemText;
                if (!string.Equals(origText, _lastLiveText, StringComparison.Ordinal))
                {
                    _lastLiveText = origText;
                    if (!string.IsNullOrEmpty(origText))
                    {
                        _hubLiveClashBtn.ItemText = origText;
                    }
                    if (_origLiveClashBtn.Image != null)
                    {
                        _hubLiveClashBtn.Image = _origLiveClashBtn.Image;
                    }
                    if (_origLiveClashBtn.LargeImage != null)
                    {
                        _hubLiveClashBtn.LargeImage = _origLiveClashBtn.LargeImage;
                    }
                }
            }
            catch
            {
            }
        }

        private static void AddSectorButton(
            RibbonPanel panel,
            string label,
            string commandClass,
            string hubAsm,
            Dictionary<string, ButtonMeta> buttons,
            string iconSourceClass,
            string tooltip,
            ImageSource customSmall = null,
            ImageSource customLarge = null)
        {
            var pbd = new PushButtonData("SectorBtn_" + label.Replace(" ", "_"), label, hubAsm, commandClass);
            pbd.AvailabilityClassName = typeof(AlwaysAvailable).FullName;
            pbd.ToolTip = tooltip;

            if (customSmall != null || customLarge != null)
            {
                if (customSmall != null) pbd.Image = customSmall;
                if (customLarge != null) pbd.LargeImage = customLarge;
            }
            else
            {
                ButtonMeta meta;
                if (buttons.TryGetValue(iconSourceClass, out meta))
                {
                    pbd.Image = meta.Image;
                    pbd.LargeImage = meta.LargeImage;
                }
            }

            panel.AddItem(pbd);
        }

        private static ImageSource CreateLiveClashSectorIcon(int size)
        {
            double s = size;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                // Rounded dark slate badge
                var bgBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42));
                var borderPen = new Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)), s * 0.05);
                dc.DrawRoundedRectangle(bgBrush, borderPen,
                    new System.Windows.Rect(s * 0.06, s * 0.06, s * 0.88, s * 0.88), s * 0.2, s * 0.2);

                // Two clashing pipes (blue + orange)
                var pipe1Pen = new Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)), s * 0.14);
                pipe1Pen.StartLineCap = PenLineCap.Round;
                pipe1Pen.EndLineCap = PenLineCap.Round;
                dc.DrawLine(pipe1Pen, new System.Windows.Point(s * 0.22, s * 0.72), new System.Windows.Point(s * 0.72, s * 0.28));

                var pipe2Pen = new Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(249, 115, 22)), s * 0.14);
                pipe2Pen.StartLineCap = PenLineCap.Round;
                pipe2Pen.EndLineCap = PenLineCap.Round;
                dc.DrawLine(pipe2Pen, new System.Windows.Point(s * 0.22, s * 0.28), new System.Windows.Point(s * 0.72, s * 0.72));

                // Center clash spark
                var sparkBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 204, 21));
                dc.DrawEllipse(sparkBrush, null, new System.Windows.Point(s * 0.47, s * 0.50), s * 0.11, s * 0.11);

                // Live radar pulse ring + green live dot (top-right)
                var pulsePen = new Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(180, 34, 197, 94)), s * 0.045);
                var liveCenter = new System.Windows.Point(s * 0.76, s * 0.24);
                dc.DrawEllipse(null, pulsePen, liveCenter, s * 0.15, s * 0.15);
                var liveBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 197, 94));
                dc.DrawEllipse(liveBrush, null, liveCenter, s * 0.085, s * 0.085);
            }

            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        private static void CreateSectorPanel(
            UIControlledApplication app,
            string sectorTitle,
            Dictionary<string, ButtonMeta> buttons,
            string fallbackAsm,
            Tuple<string, string>[] commands)
        {
            RibbonPanel panel = app.CreateRibbonPanel("AOT-SHOT", sectorTitle);
            panel.Visible = false;
            SectorPanels[sectorTitle] = panel;

            foreach (var cmd in commands)
            {
                string className = cmd.Item1;
                string fallbackLabel = cmd.Item2;
                AddCommandButton(
                    panel,
                    "Hub_" + className.Replace(".", "_"),
                    fallbackLabel,
                    fallbackAsm,
                    className,
                    buttons,
                    className);
            }
        }

        private static PushButton AddCommandButton(
            RibbonPanel panel,
            string internalName,
            string fallbackLabel,
            string targetAsm,
            string targetClass,
            Dictionary<string, ButtonMeta> buttons,
            string metaKeyClass)
        {
            ButtonMeta meta;
            buttons.TryGetValue(metaKeyClass, out meta);

            string label = (meta != null && !string.IsNullOrEmpty(meta.Text))
                ? meta.Text
                : fallbackLabel;

            string asmPath = targetAsm;
            if (string.Equals(targetClass, metaKeyClass, StringComparison.Ordinal) &&
                meta != null && !string.IsNullOrEmpty(meta.AssemblyName))
            {
                asmPath = meta.AssemblyName;
            }

            var pbd = new PushButtonData(internalName, label, asmPath, targetClass);
            if (meta != null)
            {
                pbd.Image = meta.Image;
                pbd.LargeImage = meta.LargeImage;
                pbd.ToolTipImage = meta.ToolTipImage;
                if (!string.IsNullOrEmpty(meta.ToolTip)) pbd.ToolTip = meta.ToolTip;
                if (!string.IsNullOrEmpty(meta.LongDescription)) pbd.LongDescription = meta.LongDescription;
            }

            return panel.AddItem(pbd) as PushButton;
        }

        private static void CollectButtonsFromTab(UIControlledApplication app, string tabName, Dictionary<string, ButtonMeta> dict)
        {
            IList<RibbonPanel> panels;
            try
            {
                panels = app.GetRibbonPanels(tabName);
            }
            catch
            {
                return;
            }

            if (panels == null) return;
            foreach (var panel in panels)
            {
                CollectFromItems(panel.GetItems(), dict);
            }
        }

        private static void CollectFromItems(System.Collections.IEnumerable items, Dictionary<string, ButtonMeta> dict)
        {
            if (items == null) return;
            foreach (var item in items)
            {
                var pb = item as PushButton;
                if (pb != null && !string.IsNullOrEmpty(pb.ClassName))
                {
                    if (string.Equals(pb.ClassName, "RevitLiveClash.Addin.Commands.ToggleLiveClashCommand", StringComparison.Ordinal))
                    {
                        _origLiveClashBtn = pb;
                    }

                    dict[pb.ClassName] = new ButtonMeta
                    {
                        Text = pb.ItemText,
                        AssemblyName = pb.AssemblyName,
                        ClassName = pb.ClassName,
                        Image = pb.Image,
                        LargeImage = pb.LargeImage,
                        ToolTipImage = pb.ToolTipImage,
                        ToolTip = pb.ToolTip,
                        LongDescription = pb.LongDescription
                    };
                }
                else
                {
                    var pd = item as PulldownButton;
                    if (pd != null)
                    {
                        CollectFromItems(pd.GetItems(), dict);
                    }
                }
            }
        }
    }
}
