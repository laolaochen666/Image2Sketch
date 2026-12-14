using System;
using System.Linq;
using OpenCvSharp;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Image2Sketch
{
    public static class SketchWriter
    {
        public static int CreateSketch(IModelDoc2 model, ProcessedImage image, double targetWidthMm)
        {
            if (model == null)
                throw new InvalidOperationException("没有检测到活动零件文档。请在 SolidWorks 零件环境中使用本插件。");

            if (model.GetType() != (int)swDocumentTypes_e.swDocPART)
                throw new InvalidOperationException("第一版仅支持在零件（SLDPRT）中创建草图，请先打开或新建一个零件。");

            if (image == null || image.Contours == null || image.Contours.Count == 0)
                throw new InvalidOperationException("没有可写入的轮廓数据，请先完成图片识别。");

            if (targetWidthMm <= 0)
                throw new ArgumentOutOfRangeException("targetWidthMm", "图案宽度必须大于 0。 ");

            if (image.TotalVertices > 20000)
                throw new InvalidOperationException("当前轮廓包含超过 20,000 个顶点，为避免生成过重的草图，请提高“轮廓简化程度”后刷新预览，再生成。 ");

            SketchManager sketchManager = model.SketchManager;
            if (sketchManager.ActiveSketch != null)
                throw new InvalidOperationException("请先退出当前草图编辑状态，再选择基准面并运行 Image2Sketch。 ");

            ValidatePlaneSelection(model);

            bool oldAddToDb = sketchManager.AddToDB;
            bool oldDisplayWhenAdded = sketchManager.DisplayWhenAdded;
            bool sketchIsOpen = false;
            int createdSegments = 0;

            double metersPerPixel = (targetWidthMm / (image.Bounds.Width - 1)) / 1000.0;
            double centerX = image.Bounds.Left + (image.Bounds.Width - 1) / 2.0;
            double centerY = image.Bounds.Top + (image.Bounds.Height - 1) / 2.0;

            try
            {
                // The user must preselect one reference plane or planar face before opening the tool.
                sketchManager.InsertSketch(true);
                if (sketchManager.ActiveSketch == null) throw new InvalidOperationException("未进入草图编辑状态");
                sketchIsOpen = true;
                model.ClearSelection2(true);

                // AddToDB and DisplayWhenAdded significantly improve performance for large sketches.
                sketchManager.AddToDB = true;
                sketchManager.DisplayWhenAdded = false;

                if (image.Spans != null && image.Spans.Count > 0)
                {
                    var pts = image.Spans.SelectMany(span => span).ToArray();
                    double xmin=pts.Min(p=>p.X), xmax=pts.Max(p=>p.X);
                    centerX=(xmin+xmax)/2;
                    centerY=(pts.Min(p=>p.Y)+pts.Max(p=>p.Y))/2;
                    metersPerPixel=targetWidthMm/1000.0/(xmax-xmin);
                    foreach (var span in image.Spans)
                    {
                        double[] xyz=new double[3*span.Length];
                        for(int j=0;j<span.Length;j++)
                        {
                            xyz[3*j]=(span[j].X-centerX)*metersPerPixel;
                            xyz[3*j+1]=(centerY-span[j].Y)*metersPerPixel;
                        }
                        SketchSegment item = span.Length==2 ?
                            sketchManager.CreateLine(xyz[0],xyz[1],0,xyz[3],xyz[4],0) :
                            sketchManager.CreateSpline2(xyz, true);
                        if(item==null) throw new InvalidOperationException("样条创建失败，请检查草图或改用平滑 0。");
                        createdSegments++;
                    }
                }
                else foreach (Point[] contour in image.Contours)
                {
                    if (contour == null || contour.Length < 3)
                        continue;

                    for (int i = 0; i < contour.Length; i++)
                    {
                        Point a = contour[i];
                        Point b = contour[(i + 1) % contour.Length];

                        double dxPixels = b.X - a.X;
                        double dyPixels = b.Y - a.Y;
                        if ((dxPixels * dxPixels) + (dyPixels * dyPixels) < 0.01)
                            continue;

                        double x1 = (a.X - centerX) * metersPerPixel;
                        double y1 = (centerY - a.Y) * metersPerPixel;
                        double x2 = (b.X - centerX) * metersPerPixel;
                        double y2 = (centerY - b.Y) * metersPerPixel;

                        SketchSegment segment = sketchManager.CreateLine(x1, y1, 0.0, x2, y2, 0.0);
                        if (segment == null)
                            throw new InvalidOperationException("SolidWorks 未能创建某条草图线段。建议适当增大轮廓简化值后重试。");

                        createdSegments++;
                    }
                }

                sketchManager.InsertSketch(true);
                sketchIsOpen = false;
                if (sketchManager.ActiveSketch != null) throw new InvalidOperationException("未退出草图编辑状态");
                model.EditRebuild3();
                model.GraphicsRedraw2();
                return createdSegments;
            }
            catch
            {
                if (sketchIsOpen)
                {
                    try { sketchManager.InsertSketch(true); }
                    catch { /* Keep the original exception. */ }
                    sketchIsOpen = false;
                }
                throw;
            }
            finally
            {
                try
                {
                    sketchManager.AddToDB = oldAddToDb;
                    sketchManager.DisplayWhenAdded = oldDisplayWhenAdded;
                }
                catch { /* SOLIDWORKS may already be closing the sketch/document. */ }
            }
        }

        private static void ValidatePlaneSelection(IModelDoc2 model)
        {
            SelectionMgr selection = (SelectionMgr)model.SelectionManager;
            int count = selection.GetSelectedObjectCount2(-1);
            if (count != 1)
            {
                throw new InvalidOperationException(
                    "请先在 SolidWorks 图形区或特征树中选中一个基准面，或选中一个平面模型面，然后再打开 Image2Sketch。\r\n\r\n" +
                    "建议先选 Front Plane（前视基准面）进行第一次测试。");
            }

            int selectedType = selection.GetSelectedObjectType3(1, -1);
            if (selectedType == (int)swSelectType_e.swSelDATUMPLANES)
                return;

            if (selectedType == (int)swSelectType_e.swSelFACES)
            {
                Face2 face = selection.GetSelectedObject6(1, -1) as Face2;
                if (face != null)
                {
                    Surface surface = face.GetSurface() as Surface;
                    if (surface != null && surface.IsPlane())
                        return;
                }
            }

            throw new InvalidOperationException("当前选择不是基准面或平面模型面。请取消选择后，重新选中一个平面。 ");
        }
    }
}


