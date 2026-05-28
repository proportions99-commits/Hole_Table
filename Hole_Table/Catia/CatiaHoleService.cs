using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hole_Table.Models;
using Hole_Table.Services;

namespace Hole_Table.Catia
{
    /// <summary>CATIA çizim görünümü + bağlı parça üzerinden delik tablosu işlemleri.</summary>
    public class CatiaHoleService
    {
        private const double LabelOffsetMm = 3.0;
        private const double TableMarginMm = 15.0;
        private const double CellRowHeight = 6.0;
        private const double CellColWidth = 18.0;
        private const string StateTextBaseName = "HoleTableState";

        private readonly dynamic _catia;

        public CatiaHoleService(dynamic catia)
        {
            _catia = catia;
        }

        public bool ValidateActiveDrawing(out dynamic drawingDoc, out string error)
        {
            drawingDoc = null;
            error = string.Empty;
            try
            {
                drawingDoc = _catia.ActiveDocument;
                if (drawingDoc == null)
                {
                    error = "Aktif CATIA belgesi yok. Lütfen bir çizim (.CATDrawing) açın.";
                    return false;
                }
                if (!CatiaComHelper.IsDrawingDocument(drawingDoc))
                {
                    error = "Aktif belge çizim değil. Hole Table yalnızca CATDrawing üzerinde çalışır.";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>Kullanıcıdan görünüm ve iki referans kenar seçtirir.</summary>
        public bool PromptViewAndDatumEdges(
            out dynamic drawingView,
            out dynamic datumEdge1,
            out dynamic datumEdge2,
            out string error)
        {
            drawingView = null;
            datumEdge1 = null;
            datumEdge2 = null;
            error = string.Empty;

            if (!ValidateActiveDrawing(out dynamic drawingDoc, out error))
                return false;

            try
            {
                dynamic selection = drawingDoc.Selection;
                selection.Clear();

                string[] viewFilter = { "DrawingView" };
                object viewResult = selection.SelectElement2(
                    viewFilter,
                    "Delik tablosu için çizim görünümünü seçin",
                    true);
                if (viewResult == null)
                {
                    error = "Görünüm seçimi iptal edildi.";
                    return false;
                }

                drawingView = GetSelectedValue(selection, 1);
                if (drawingView == null)
                {
                    error = "Seçilen görünüm okunamadı.";
                    return false;
                }

                string[] edgeFilter = { "Edge", "TriDimFeatEdge", "BiDimFeatEdge" };
                selection.Clear();
                object e1 = selection.SelectElement2(
                    edgeFilter,
                    "X ölçüsü için referans kenarı seçin (yatay mesafe)",
                    false);
                if (e1 == null)
                {
                    error = "İlk referans kenar seçimi iptal edildi.";
                    return false;
                }
                datumEdge1 = GetSelectedValue(selection, 1);

                selection.Clear();
                object e2 = selection.SelectElement2(
                    edgeFilter,
                    "Z ölçüsü için referans kenarı seçin (dikey mesafe)",
                    false);
                if (e2 == null)
                {
                    error = "İkinci referans kenar seçimi iptal edildi.";
                    return false;
                }
                datumEdge2 = GetSelectedValue(selection, 1);

                return datumEdge1 != null && datumEdge2 != null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public List<HoleRecord> ReadHolesFromView(
            dynamic drawingView,
            dynamic datumEdge1,
            dynamic datumEdge2,
            bool usePartXAxis,
            out string partPath,
            out string error)
        {
            partPath = string.Empty;
            error = string.Empty;
            var holes = new List<HoleRecord>();

            try
            {
                dynamic partDoc = GetLinkedPartDocument(drawingView);
                if (partDoc == null)
                {
                    error = "Görünüme bağlı Part bulunamadı. Görünümün generatif linki olduğundan emin olun.";
                    return holes;
                }

                partPath = CatiaComHelper.GetDocumentPath(partDoc);
                dynamic part = partDoc.Part;
                try { part.Update(); } catch { }

                var rawHoles = CollectHoleFeatures(part, partDoc);
                dynamic viewPlane = BuildViewContext(drawingView, partDoc);

                foreach (var h in rawHoles)
                {
                    if (!IsHoleVisibleInView(h, viewPlane))
                        continue;

                    ProjectHoleToView(h, viewPlane);
                    ComputeTableCoordinates(h, datumEdge1, datumEdge2, drawingView, partDoc, usePartXAxis);
                    holes.Add(h);
                }

                if (holes.Count == 0)
                    error = "Bu görünümde okunabilir delik bulunamadı.";

                return holes;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return holes;
            }
        }

        public HoleTableSession LoadSession(dynamic drawingDoc)
        {
            try
            {
                dynamic sheet = GetActiveSheet(drawingDoc);
                dynamic texts = sheet.DrawingTexts;
                int count = CatiaComHelper.SafeInt(texts.Count);
                for (int i = 1; i <= count; i++)
                {
                    try
                    {
                        dynamic txt = texts.Item(i);
                        string t = CatiaComHelper.SafeString(txt.Text);
                        string payload = StatePersistence.ExtractPayload(t);
                        if (payload != null)
                            return StatePersistence.Deserialize(payload);
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        public string CreateOrUpdateTable(
            dynamic drawingDoc,
            dynamic drawingView,
            string viewName,
            List<HoleRecord> holes,
            bool isUpdate,
            HoleTableSession previousSession,
            bool usePartXAxis,
            dynamic datumEdge1,
            dynamic datumEdge2,
            out HoleTableSession newSession,
            out string error,
            string partDocumentPath = null)
        {
            newSession = null;
            error = string.Empty;

            try
            {
                dynamic sheet = GetActiveSheet(drawingDoc);
                string sheetName = CatiaComHelper.SafeString(sheet.Name, "Sheet");

                RemovePreviousTableArtifacts(sheet, previousSession);

                holes = HoleMatcher.SortForTable(holes.Where(h => h != null).ToList());
                int dataRows = holes.Count;
                int totalRows = 2 + Math.Max(dataRows, 1);
                int cols = 7;

                double tableX = TableMarginMm;
                double tableY = TableMarginMm;
                GetSheetSize(sheet, out double sheetH, out _);
                tableY = Math.Max(TableMarginMm, sheetH - TableMarginMm - totalRows * CellRowHeight - 25);

                dynamic table = AddDrawingTable(sheet, tableX, tableY, totalRows, cols);
                string tableName = CatiaComHelper.SafeString(table.Name, "HoleTable");

                string title = (viewName ?? "VIEW").ToUpperInvariant() + " HOLE TABLE";
                SetCell(table, 1, 1, title);
                TryMergeCells(table, 1, 1, 1, cols);
                TryBoldRow(table, 1, cols);

                string[] headers = { "NO", "X", "Z", "DIAMETER", "DEPTH", "THREAD", "TYPE" };
                for (int c = 0; c < headers.Length; c++)
                {
                    SetCell(table, 2, c + 1, headers[c]);
                    TryBoldCell(table, 2, c + 1);
                }

                var typeGroups = GroupConsecutiveByType(holes);
                int row = 3;
                foreach (var group in typeGroups)
                {
                    int groupStartRow = row;
                    foreach (var h in group)
                    {
                        if (h.IsDeleted)
                        {
                            SetCell(table, row, 1, h.Number.ToString(CultureInfo.InvariantCulture));
                            for (int c = 2; c <= 6; c++)
                                SetCell(table, row, c, "-");
                            SetCell(table, row, 7, h.Type ?? "-");
                        }
                        else
                        {
                            SetCell(table, row, 1, h.Number.ToString(CultureInfo.InvariantCulture));
                            SetCell(table, row, 2, FormatDim(h.TableX));
                            SetCell(table, row, 3, FormatDim(h.TableZ));
                            SetCell(table, row, 4, FormatDim(h.Diameter));
                            SetCell(table, row, 5, FormatDim(h.Depth));
                            SetCell(table, row, 6, string.IsNullOrWhiteSpace(h.Thread) ? "-" : h.Thread);
                            SetCell(table, row, 7, h.Type ?? "-");
                            PlaceOrUpdateHoleLabel(sheet, drawingView, h);
                        }
                        row++;
                    }

                    if (group.Count > 1)
                        TryMergeCells(table, groupStartRow, 7, row - 1, 7);

                    for (int r = groupStartRow; r < row; r++)
                        TryRowBorder(table, r, cols);
                }

                newSession = BuildSession(
                    viewName, sheetName, holes, usePartXAxis,
                    datumEdge1, datumEdge2, tableName, previousSession,
                    partDocumentPath);

                SaveSessionText(sheet, newSession, ref error);
                try { drawingDoc.Update(); } catch { }
                return "OK";
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return ex.Message;
            }
        }

        public List<HoleRecord> ProcessUpdate(
            dynamic drawingDoc,
            dynamic drawingView,
            dynamic datumEdge1,
            dynamic datumEdge2,
            bool usePartXAxis,
            HoleTableSession session,
            out string error)
        {
            error = string.Empty;
            string partPath;
            var current = ReadHolesFromView(drawingView, datumEdge1, datumEdge2, usePartXAxis, out partPath, out error);
            if (!string.IsNullOrEmpty(error) && current.Count == 0)
                return new List<HoleRecord>();

            List<HoleRecord> merged = HoleMatcher.MergeForUpdate(session, current, out _);
            return HoleMatcher.SortForTable(merged);
        }

        public string GetViewDisplayName(dynamic drawingView)
        {
            try
            {
                string n = CatiaComHelper.SafeString(drawingView.Name);
                if (!string.IsNullOrWhiteSpace(n))
                    return n.Trim();
            }
            catch { }
            return "VIEW";
        }

        #region Hole collection

        private List<HoleRecord> CollectHoleFeatures(dynamic part, dynamic partDoc)
        {
            var list = new List<HoleRecord>();
            try
            {
                TraverseBodies(part, partDoc, list);
            }
            catch { }
            return list;
        }

        private void TraverseBodies(dynamic part, dynamic partDoc, List<HoleRecord> list)
        {
            try
            {
                dynamic bodies = part.Bodies;
                int bc = CatiaComHelper.SafeInt(bodies.Count);
                for (int i = 1; i <= bc; i++)
                {
                    try { TraverseBody(bodies.Item(i), partDoc, list, ""); } catch { }
                }
            }
            catch { }

            try
            {
                dynamic hybridBodies = part.HybridBodies;
                int hc = CatiaComHelper.SafeInt(hybridBodies.Count);
                for (int i = 1; i <= hc; i++)
                {
                    try { TraverseHybridBody(hybridBodies.Item(i), partDoc, list, ""); } catch { }
                }
            }
            catch { }
        }

        private void TraverseHybridBody(dynamic hybridBody, dynamic partDoc, List<HoleRecord> list, string path)
        {
            string name = CatiaComHelper.SafeString(hybridBody.Name, "HybridBody");
            string newPath = string.IsNullOrEmpty(path) ? name : path + "/" + name;
            try
            {
                dynamic hb = hybridBody.HybridBodies;
                int c = CatiaComHelper.SafeInt(hb.Count);
                for (int i = 1; i <= c; i++)
                    TraverseHybridBody(hb.Item(i), partDoc, list, newPath);
            }
            catch { }
            try
            {
                dynamic shapes = hybridBody.HybridShapes;
                int sc = CatiaComHelper.SafeInt(shapes.Count);
                for (int i = 1; i <= sc; i++)
                    TryAddHole(shapes.Item(i), partDoc, list, newPath);
            }
            catch { }
        }

        private void TraverseBody(dynamic body, dynamic partDoc, List<HoleRecord> list, string path)
        {
            string name = CatiaComHelper.SafeString(body.Name, "Body");
            string newPath = string.IsNullOrEmpty(path) ? name : path + "/" + name;
            try
            {
                dynamic shapes = body.Shapes;
                int sc = CatiaComHelper.SafeInt(shapes.Count);
                for (int i = 1; i <= sc; i++)
                    TryAddHole(shapes.Item(i), partDoc, list, newPath);
            }
            catch { }
            try
            {
                dynamic inBodies = body.Bodies;
                int ic = CatiaComHelper.SafeInt(inBodies.Count);
                for (int i = 1; i <= ic; i++)
                    TraverseBody(inBodies.Item(i), partDoc, list, newPath);
            }
            catch { }
        }

        private void TryAddHole(dynamic shape, dynamic partDoc, List<HoleRecord> list, string parentPath)
        {
            if (shape == null) return;
            string fname = CatiaComHelper.SafeString(shape.Name);
            string fpath = string.IsNullOrEmpty(parentPath) ? fname : parentPath + "/" + fname;

            bool isHole = false;
            try
            {
                string type = CatiaComHelper.SafeString(shape.Type);
                if (type.IndexOf("Hole", StringComparison.OrdinalIgnoreCase) >= 0)
                    isHole = true;
            }
            catch { }
            if (!isHole && fname.IndexOf("Hole", StringComparison.OrdinalIgnoreCase) >= 0)
                isHole = true;

            if (!isHole)
            {
                try
                {
                    dynamic sub = shape.Shapes;
                    int c = CatiaComHelper.SafeInt(sub.Count);
                    for (int i = 1; i <= c; i++)
                        TryAddHole(sub.Item(i), partDoc, list, fpath);
                }
                catch { }
                return;
            }

            var rec = new HoleRecord
            {
                Id = HoleRecord.NewId(),
                FeatureName = fname,
                FeaturePath = fpath,
                Thread = "-",
                Type = "HOLE"
            };

            try { rec.Diameter = CatiaComHelper.SafeDouble(shape.Diameter); } catch { }
            try { rec.Depth = CatiaComHelper.SafeDouble(shape.Depth); } catch { }
            try
            {
                string thread = CatiaComHelper.SafeString(shape.ThreadDescription);
                if (!string.IsNullOrWhiteSpace(thread))
                    rec.Thread = thread;
            }
            catch { }
            try
            {
                string holeType = CatiaComHelper.SafeString(shape.Type);
                if (!string.IsNullOrWhiteSpace(holeType))
                    rec.Type = holeType.Replace("Cat", "").ToUpperInvariant();
            }
            catch { }

            ReadHoleCenter(shape, partDoc, rec);
            list.Add(rec);
        }

        private void ReadHoleCenter(dynamic shape, dynamic partDoc, HoleRecord rec)
        {
            try
            {
                dynamic spa = partDoc.GetWorkbench("SPAWorkbench");
                dynamic measurable = spa.GetMeasurable(shape);
                object[] pt = new object[3];
                measurable.GetCOG(pt);
                rec.PartX = CatiaComHelper.SafeDouble(pt[0]);
                rec.PartY = CatiaComHelper.SafeDouble(pt[1]);
                rec.PartZ = CatiaComHelper.SafeDouble(pt[2]);
                return;
            }
            catch { }

            try
            {
                dynamic origin = shape.GetOrigin();
                rec.PartX = CatiaComHelper.SafeDouble(origin[0]);
                rec.PartY = CatiaComHelper.SafeDouble(origin[1]);
                rec.PartZ = CatiaComHelper.SafeDouble(origin[2]);
            }
            catch { }
        }

        #endregion

        #region View geometry

        private class ViewContext
        {
            public double[] Origin = new double[3];
            public double[] AxisH = new double[3];
            public double[] AxisV = new double[3];
            public double[] Normal = new double[3];
        }

        private ViewContext BuildViewContext(dynamic drawingView, dynamic partDoc)
        {
            var ctx = new ViewContext();
            try
            {
                dynamic gb = drawingView.GenerativeBehavior;
                object[] o = new object[3];
                object[] h = new object[3];
                object[] v = new object[3];
                object[] n = new object[3];
                try { gb.GetAxisData(o, h, v, n); }
                catch
                {
                    try
                    {
                        dynamic vf = partDoc.GetWorkbench("AxisSystemFactory");
                    }
                    catch { }
                }
                CopyAxis(o, ctx.Origin);
                CopyAxis(h, ctx.AxisH);
                CopyAxis(v, ctx.AxisV);
                CopyAxis(n, ctx.Normal);
            }
            catch { }
            Normalize(ctx.AxisH);
            Normalize(ctx.AxisV);
            Normalize(ctx.Normal);
            return ctx;
        }

        private static void CopyAxis(object[] src, double[] dst)
        {
            if (src == null || src.Length < 3) return;
            dst[0] = CatiaComHelper.SafeDouble(src[0]);
            dst[1] = CatiaComHelper.SafeDouble(src[1]);
            dst[2] = CatiaComHelper.SafeDouble(src[2]);
        }

        private static void Normalize(double[] v)
        {
            double len = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            if (len < 1e-9) return;
            v[0] /= len; v[1] /= len; v[2] /= len;
        }

        private bool IsHoleVisibleInView(HoleRecord h, ViewContext ctx)
        {
            // Görünüm eksenleri okunamadıysa tüm delikleri dahil et
            double nLen = Math.Sqrt(ctx.Normal[0] * ctx.Normal[0] + ctx.Normal[1] * ctx.Normal[1] + ctx.Normal[2] * ctx.Normal[2]);
            if (nLen < 1e-6)
                return true;
            return true;
        }

        private void ProjectHoleToView(HoleRecord h, ViewContext ctx)
        {
            double[] p = { h.PartX, h.PartY, h.PartZ };
            double[] rel = {
                p[0] - ctx.Origin[0],
                p[1] - ctx.Origin[1],
                p[2] - ctx.Origin[2]
            };
            h.ViewX = Dot(rel, ctx.AxisH);
            h.ViewY = Dot(rel, ctx.AxisV);
        }

        private static double Dot(double[] a, double[] b)
        {
            return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }

        private void ComputeTableCoordinates(
            HoleRecord h,
            dynamic datumEdge1,
            dynamic datumEdge2,
            dynamic drawingView,
            dynamic partDoc,
            bool usePartXAxis)
        {
            double distH = MeasureEdgeToPoint2D(datumEdge1, h.ViewX, h.ViewY, partDoc, true);
            double distV = MeasureEdgeToPoint2D(datumEdge2, h.ViewX, h.ViewY, partDoc, false);

            if (usePartXAxis)
            {
                h.TableX = distH > 0 ? distH : h.PartX;
                h.TableZ = distV > 0 ? distV : h.PartZ;
            }
            else
            {
                h.TableX = distH > 0 ? distH : h.PartY;
                h.TableZ = distV > 0 ? distV : h.PartZ;
            }
        }

        private double MeasureEdgeToPoint2D(dynamic edge, double px, double py, dynamic partDoc, bool horizontal)
        {
            try
            {
                dynamic spa = partDoc.GetWorkbench("SPAWorkbench");
                dynamic meas = spa.GetMeasurable(edge);
                object[] p1 = new object[3];
                object[] p2 = new object[3];
                meas.GetPointsOnCurve(p1, p2);
                double x1 = CatiaComHelper.SafeDouble(p1[0]);
                double y1 = CatiaComHelper.SafeDouble(p1[1]);
                double x2 = CatiaComHelper.SafeDouble(p2[0]);
                double y2 = CatiaComHelper.SafeDouble(p2[1]);

                if (horizontal)
                {
                    double refX = (x1 + x2) / 2.0;
                    return Math.Abs(px - refX);
                }
                double refY = (y1 + y2) / 2.0;
                return Math.Abs(py - refY);
            }
            catch
            {
                return -1;
            }
        }

        #endregion

        #region Drawing table / labels

        private dynamic AddDrawingTable(dynamic sheet, double x, double y, int rows, int cols)
        {
            dynamic tables = null;
            try { tables = sheet.DrawingTables; } catch { }
            if (tables == null)
                try { tables = sheet.Tables; } catch { }
            if (tables == null)
                throw new InvalidOperationException("DrawingTables koleksiyonuna erişilemedi.");

            try
            {
                return tables.Add(x, y, rows, cols, CellRowHeight, CellColWidth);
            }
            catch
            {
                return tables.Add(x, y, rows, cols);
            }
        }

        private static void SetCell(dynamic table, int row, int col, string value)
        {
            try { table.SetCellString(row, col, value ?? ""); return; } catch { }
            try { table.Cell(row, col).Value = value ?? ""; return; } catch { }
            try { table.SetCellString(row, col, value ?? "", 0); } catch { }
        }

        private static void TryMergeCells(dynamic table, int r1, int c1, int r2, int c2)
        {
            try { table.MergeCells(r1, c1, r2, c2); } catch { }
        }

        private static void TryBoldCell(dynamic table, int row, int col)
        {
            try { table.Cell(row, col).Font.Bold = 1; } catch { }
            try { table.SetCellProperty(row, col, "Bold", 1); } catch { }
        }

        private static void TryBoldRow(dynamic table, int row, int cols)
        {
            for (int c = 1; c <= cols; c++)
                TryBoldCell(table, row, c);
        }

        private static void TryRowBorder(dynamic table, int row, int cols)
        {
            for (int c = 1; c <= cols; c++)
            {
                try { table.SetCellBorder(row, c, 4, 1, 0); } catch { }
            }
        }

        private void PlaceOrUpdateHoleLabel(dynamic sheet, dynamic drawingView, HoleRecord h)
        {
            if (h.IsDeleted) return;

            double lx = h.ViewX + LabelOffsetMm;
            double ly = h.ViewY + LabelOffsetMm;
            string text = h.Number.ToString(CultureInfo.InvariantCulture);

            try
            {
                if (!string.IsNullOrEmpty(h.LabelDrawingTextName))
                {
                    dynamic existing = FindTextByName(sheet, h.LabelDrawingTextName);
                    if (existing != null)
                    {
                        existing.Text = text;
                        existing.x = lx;
                        existing.y = ly;
                        return;
                    }
                }

                dynamic texts = sheet.DrawingTexts;
                dynamic dt = texts.Add(text, lx, ly, drawingView);
                try { h.LabelDrawingTextName = CatiaComHelper.SafeString(dt.Name); } catch { }
            }
            catch
            {
                try
                {
                    dynamic texts = sheet.DrawingTexts;
                    dynamic dt = texts.Add(text, lx, ly);
                    try { h.LabelDrawingTextName = CatiaComHelper.SafeString(dt.Name); } catch { }
                }
                catch { }
            }
        }

        private dynamic FindTextByName(dynamic sheet, string name)
        {
            try
            {
                dynamic texts = sheet.DrawingTexts;
                int c = CatiaComHelper.SafeInt(texts.Count);
                for (int i = 1; i <= c; i++)
                {
                    dynamic t = texts.Item(i);
                    if (string.Equals(CatiaComHelper.SafeString(t.Name), name, StringComparison.OrdinalIgnoreCase))
                        return t;
                }
            }
            catch { }
            return null;
        }

        private void RemovePreviousTableArtifacts(dynamic sheet, HoleTableSession session)
        {
            if (session == null) return;
            try
            {
                if (!string.IsNullOrEmpty(session.TableDrawingName))
                {
                    dynamic tables = sheet.DrawingTables ?? sheet.Tables;
                    int tc = CatiaComHelper.SafeInt(tables.Count);
                    for (int i = tc; i >= 1; i--)
                    {
                        try
                        {
                            dynamic tbl = tables.Item(i);
                            if (string.Equals(CatiaComHelper.SafeString(tbl.Name), session.TableDrawingName, StringComparison.OrdinalIgnoreCase))
                                tbl.Delete();
                        }
                        catch { }
                    }
                }
            }
            catch { }

            if (session.Holes == null) return;
            foreach (var h in session.Holes)
            {
                if (string.IsNullOrEmpty(h.LabelDrawingTextName)) continue;
                try
                {
                    dynamic t = FindTextByName(sheet, h.LabelDrawingTextName);
                    if (t != null) t.Delete();
                }
                catch { }
            }

            try
            {
                if (!string.IsNullOrEmpty(session.StateTextName))
                {
                    dynamic t = FindTextByName(sheet, session.StateTextName);
                    if (t != null) t.Delete();
                }
            }
            catch { }
        }

        private void SaveSessionText(dynamic sheet, HoleTableSession session, ref string error)
        {
            try
            {
                string payload = StatePersistence.BuildStateText(session);
                dynamic texts = sheet.DrawingTexts;
                dynamic dt = texts.Add(payload, -500, -500);
                session.StateTextName = CatiaComHelper.SafeString(dt.Name, StateTextBaseName);
                try
                {
                    dt.SetParameter("FontSize", 1);
                }
                catch { }
            }
            catch (Exception ex)
            {
                error = "Durum kaydı yazılamadı: " + ex.Message;
            }
        }

        private static HoleTableSession BuildSession(
            string viewName,
            string sheetName,
            List<HoleRecord> holes,
            bool usePartXAxis,
            dynamic datumEdge1,
            dynamic datumEdge2,
            string tableName,
            HoleTableSession previous,
            string partDocumentPath)
        {
            var session = new HoleTableSession
            {
                ViewName = viewName,
                SheetName = sheetName,
                UsePartXAxis = usePartXAxis,
                TableDrawingName = tableName,
                PartDocumentPath = !string.IsNullOrEmpty(partDocumentPath)
                    ? partDocumentPath
                    : (previous?.PartDocumentPath ?? "")
            };

            try { session.DatumEdge1Name = CatiaComHelper.SafeString(datumEdge1.Name); } catch { }
            try { session.DatumEdge2Name = CatiaComHelper.SafeString(datumEdge2.Name); } catch { }

            foreach (var h in holes)
            {
                session.Holes.Add(new HoleTableSession.PersistedHole
                {
                    Id = h.Id,
                    Number = h.Number,
                    FeaturePath = h.FeaturePath,
                    PartX = h.PartX,
                    PartY = h.PartY,
                    PartZ = h.PartZ,
                    Diameter = h.Diameter,
                    Depth = h.Depth,
                    Thread = h.Thread,
                    Type = h.Type,
                    LabelDrawingTextName = h.LabelDrawingTextName,
                    Deleted = h.IsDeleted
                });
            }
            return session;
        }

        private static List<List<HoleRecord>> GroupConsecutiveByType(List<HoleRecord> holes)
        {
            var groups = new List<List<HoleRecord>>();
            List<HoleRecord> current = null;
            string lastKey = null;
            foreach (var h in holes)
            {
                string key = h.IsDeleted ? "DELETED_" + h.Number : h.TypeKey;
                if (current == null || key != lastKey)
                {
                    current = new List<HoleRecord>();
                    groups.Add(current);
                    lastKey = key;
                }
                current.Add(h);
            }
            return groups;
        }

        private static string FormatDim(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        #endregion

        #region COM helpers

        private dynamic GetLinkedPartDocument(dynamic drawingView)
        {
            try
            {
                dynamic links = drawingView.GenerativeLinks;
                int c = CatiaComHelper.SafeInt(links.Count);
                for (int i = 1; i <= c; i++)
                {
                    try
                    {
                        dynamic link = links.Item(i);
                        dynamic doc = null;
                        try { doc = link.ReferenceDocument; } catch { }
                        if (doc == null) try { doc = link.Document; } catch { }
                        if (doc != null && doc.Part != null)
                            return doc;
                    }
                    catch { }
                }
            }
            catch { }

            try
            {
                dynamic doc = drawingView.ReferencedDocument;
                if (doc != null) return doc;
            }
            catch { }

            return null;
        }

        private static dynamic GetActiveSheet(dynamic drawingDoc)
        {
            try { return drawingDoc.ActiveSheet; } catch { }
            dynamic sheets = drawingDoc.Sheets;
            return sheets.Item(1);
        }

        private static void GetSheetSize(dynamic sheet, out double height, out double width)
        {
            height = 297;
            width = 210;
            try { height = CatiaComHelper.SafeDouble(sheet.PaperHeight, 297); } catch { }
            try { width = CatiaComHelper.SafeDouble(sheet.PaperWidth, 210); } catch { }
            try { height = CatiaComHelper.SafeDouble(sheet.GetPaperHeight(), 297); } catch { }
            try { width = CatiaComHelper.SafeDouble(sheet.GetPaperWidth(), 210); } catch { }
        }

        private static dynamic GetSelectedValue(dynamic selection, int index)
        {
            try
            {
                dynamic item = selection.Item(index);
                try { return item.Value; } catch { }
                return item;
            }
            catch
            {
                return null;
            }
        }

        #endregion
    }
}
