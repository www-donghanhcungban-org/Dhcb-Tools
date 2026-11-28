#if DEBUG
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

namespace HTTools.Core
{
    /// <summary>
    /// Lệnh kiểm thử (chỉ có trong bản Debug): HT__DUMP ghi toàn bộ đối tượng Model ra file UTF-8 để soát kết quả
    /// khi chạy accoreconsole. Mỗi dòng: Handle \t DXF \t Layer \t chi tiết.
    /// </summary>
    public static class DevCommands
    {
        static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        static string P(Autodesk.AutoCAD.Geometry.Point3d p) => "(" + F(p.X) + "," + F(p.Y) + "," + F(p.Z) + ")";

        [CommandMethod("HT__DUMP", CommandFlags.Modal)]
        public static void Dump() => Cad.Run("HT__DUMP", () =>
        {
            var path = Ask.Text("File kết quả", Path.Combine(Env.DataDir, "dump.txt"));
            var sb = new StringBuilder();
            Cad.Tx((tr, db, space) =>
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId id in ms)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e == null) continue;
                    sb.Append(e.Handle).Append('\t').Append(e.GetRXClass().DxfName).Append('\t').Append(e.Layer).Append('\t');
                    switch (e)
                    {
                        case Line l: sb.Append("A=" + P(l.StartPoint) + " B=" + P(l.EndPoint) + " L=" + F(l.Length)); break;
                        case Polyline pl:
                            sb.Append("n=" + pl.NumberOfVertices + " closed=" + pl.Closed + " L=" + F(pl.Length) + " v=");
                            for (int i = 0; i < Math.Min(pl.NumberOfVertices, 60); i++)
                            {
                                var v = pl.GetPoint2dAt(i);
                                sb.Append("(" + F(v.X) + "," + F(v.Y) + (Math.Abs(pl.GetBulgeAt(i)) > 1e-9 ? ",b" + F(pl.GetBulgeAt(i)) : "") + ")");
                            }
                            break;
                        case Circle c: sb.Append("C=" + P(c.Center) + " R=" + F(c.Radius)); break;
                        case Arc a: sb.Append("C=" + P(a.Center) + " R=" + F(a.Radius) + " a0=" + F(a.StartAngle * 180 / Math.PI) + " a1=" + F(a.EndAngle * 180 / Math.PI)); break;
                        case DBText t:
                            sb.Append("text=\"" + t.TextString + "\" pos=" + P(t.Position) + " align=" + P(t.AlignmentPoint) + " h=" + F(t.Height) + " rot=" + F(t.Rotation * 180 / Math.PI)
                                      + " hm=" + t.HorizontalMode + " vm=" + t.VerticalMode + " style=" + ((TextStyleTableRecord)tr.GetObject(t.TextStyleId, OpenMode.ForRead)).Name);
                            break;
                        case MText m: sb.Append("mtext=\"" + m.Contents.Replace("\n", "\\n") + "\" loc=" + P(m.Location) + " h=" + F(m.TextHeight) + " rot=" + F(m.Rotation * 180 / Math.PI)); break;
                        case Table tb: // Table kế thừa BlockReference -> phải đứng trước
                            sb.Append("table=" + tb.Rows.Count + "x" + tb.Columns.Count + " pos=" + P(tb.Position));
                            for (int r = 0; r < Math.Min(tb.Rows.Count, 40); r++)
                            {
                                sb.Append(" |");
                                for (int c = 0; c < tb.Columns.Count; c++) sb.Append(tb.Cells[r, c].TextString).Append(';');
                            }
                            break;
                        case BlockReference br:
                            sb.Append("block=" + Blocks.EffectiveName(tr, br) + " pos=" + P(br.Position) + " sc=" + F(br.ScaleFactors.X) + " rot=" + F(br.Rotation * 180 / Math.PI));
                            foreach (var kv in Blocks.ReadAttributes(tr, br)) sb.Append(" " + kv.Key + "=\"" + kv.Value + "\"");
                            break;
                        case Hatch h: sb.Append("area=" + F(h.Area)); break;
                        case Dimension d: sb.Append("dim=" + F(d.Measurement) + " text=\"" + d.DimensionText + "\""); break;
                    }
                    sb.AppendLine();
                }
                sb.AppendLine("#BLOCKS");
                foreach (ObjectId id in bt)
                {
                    var b = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (b.IsLayout || b.IsAnonymous) continue;
                    int n = 0; foreach (ObjectId _ in b) n++;
                    sb.AppendLine(b.Name + "\tentities=" + n + "\tattdefs=" + b.HasAttributeDefinitions);
                }
                sb.AppendLine("#LAYERS");
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                foreach (ObjectId id in lt)
                {
                    var l = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    var ltr = (LinetypeTableRecord)tr.GetObject(l.LinetypeObjectId, OpenMode.ForRead);
                    sb.AppendLine(l.Name + "\tcolor=" + l.Color.ColorIndex + "\tlt=" + ltr.Name);
                }
                sb.AppendLine("#TEXTSTYLES");
                var ts = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                foreach (ObjectId id in ts)
                {
                    var s = (TextStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    sb.AppendLine(s.Name + "\tfont=" + s.Font.TypeFace + "\tfile=" + s.FileName);
                }
            });
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Cad.Msg("HT__DUMP -> " + path);
        });

        /// <summary>HT__PICK: thử các hàm hỏi của Core (đoạn, đường đi, vùng, chọn/Enter=tất cả) + ghi nhãn.</summary>
        [CommandMethod("HT__PICK", CommandFlags.Modal)]
        public static void TestPick() => Cad.Run("HT__PICK", () =>
        {
            var s = Ask.SegmentOrEnter("Chọn đoạn");
            if (s.HasValue) Cad.Msg("SEG A=" + P(s.Value.A) + " B=" + P(s.Value.B) + " At=" + P(s.Value.At) + " layer=" + s.Value.Layer);
            else Cad.Msg("SEG none");
            var path = Ask.Path("ống");
            Cad.Msg("PATH n=" + path.NumberOfVertices + " L=" + F(path.Length));
            var reg = Ask.Region("Vùng");
            Cad.Msg("REGION n=" + reg.Count + " p0=" + P(reg[0]));
            var ids = Ask.SelectOrAll("Chọn line", Ask.TypeFilter("LINE"));
            Cad.Msg("SELECT n=" + ids.Length);
            Cad.Tx((tr, db, space) =>
            {
                var t = Draw.LabelOnPath(tr, db, space, path, "300x200", Settings.Paper(1), Layers.GhiChu.Ensure(tr, db));
                Cad.Msg("LABEL pos=" + P(t.AlignmentPoint) + " rot=" + F(t.Rotation * 180 / Math.PI));
            });
        });

        /// <summary>HT__BLK: thử Blocks.Ensure/Put/PutAttribute/Insert (block HT__TEST có thuộc tính TEN).</summary>
        [CommandMethod("HT__BLK", CommandFlags.Modal)]
        public static void TestBlk() => Cad.Run("HT__BLK", () =>
        {
            Cad.Tx((tr, db, space) =>
            {
                var id = Blocks.Ensure(tr, db, "HT__TEST", (btr, t) =>
                {
                    Blocks.Put(t, btr, new Autodesk.AutoCAD.DatabaseServices.Circle(Autodesk.AutoCAD.Geometry.Point3d.Origin, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, 2));
                    Blocks.Put(t, btr, new Autodesk.AutoCAD.DatabaseServices.Line(new Autodesk.AutoCAD.Geometry.Point3d(-2, 0, 0), new Autodesk.AutoCAD.Geometry.Point3d(2, 0, 0)));
                    Blocks.PutAttribute(t, db, btr, "TEN", "Tên", "A", new Autodesk.AutoCAD.Geometry.Point3d(0, -4, 0), 2.5);
                });
                var br = Blocks.Insert(tr, db, space, id, new Autodesk.AutoCAD.Geometry.Point3d(1000, 1000, 0), Settings.SymbolScale, 0, Layers.GhiChu.Ensure(tr, db),
                    new System.Collections.Generic.Dictionary<string, string> { { "TEN", "XYZ" } });
                Cad.Msg("HT__BLK OK: " + Blocks.EffectiveName(tr, br) + " TEN=" + Blocks.ReadAttributes(tr, br)["TEN"]);
            });
        });

        /// <summary>HT__CUIX đường_dẫn: sinh thử file menu .cuix (kiểm phần AcCui không cần giao diện).</summary>
        [CommandMethod("HT__CUIX", CommandFlags.Modal)]
        public static void TestCuix() => Cad.Run("HT__CUIX", () =>
        {
            var path = Ask.Text("File .cuix", Path.Combine(Env.DataDir, "test.cuix"));
            int n = CuixTo(path);
            Cad.Msg("HT__CUIX -> " + path + " (" + n + " lệnh)");
        });

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int CuixTo(string path) => Ui.MenuBuilder.BuildCuixTo(path);

        /// <summary>HT__SET khoa giatri: đặt cài đặt khi kiểm thử (VD HT__SET TyLe 100).</summary>
        [CommandMethod("HT__SET", CommandFlags.Modal)]
        public static void SetSetting() => Cad.Run("HT__SET", () =>
        {
            var k = Ask.Text("Khoá");
            var v = Ask.Text("Giá trị");
            Settings.Set(k, v);
            Cad.Msg("Đặt " + k + "=" + v);
        });
    }
}
#endif
