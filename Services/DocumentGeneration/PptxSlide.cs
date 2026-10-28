using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO.Packaging;
using System.Linq;
using System.Xml.Linq;
using static GmRdsDocsGenerator.Services.DocumentGeneration.PptxDocument;

namespace GmRdsDocsGenerator.Services.DocumentGeneration
{
    /// <summary> A run of text with its own formatting. Null values inherit the slide master's defaults </summary>
    internal class PptxRun
    {
        public PptxRun(string text) { Text = text; }
        public string Text { get; set; }
        /// <summary> Font size in points </summary>
        public double? Size { get; set; }
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        /// <summary> RGB hex, e.g. "0000FF" </summary>
        public string Color { get; set; }
        public string Font { get; set; }
    }

    internal class PptxParagraph
    {
        public PptxParagraph(params PptxRun[] runs) { Runs = runs.ToList(); }
        public List<PptxRun> Runs { get; }
        public PptxAlignment Alignment { get; set; } = PptxAlignment.Left;
    }

    internal enum PptxAlignment { Left, Centre, Right }

    /// <summary> Builds one slide's shape tree. All positions and sizes are in inches from the slide's top left corner </summary>
    internal sealed class PptxSlide
    {
        const double EmuPerInch = 914400;
        const double EmuPerPoint = 12700;

        readonly PptxDocument document;
        readonly PackagePart part;
        readonly XElement shapeTree;
        int nextShapeId = 2; //1 is the shape tree itself

        internal PptxSlide(PptxDocument document, PackagePart part)
        {
            this.document = document;
            this.part = part;
            shapeTree = new XElement(P + "spTree",
                new XElement(P + "nvGrpSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", 1), new XAttribute("name", "")),
                    new XElement(P + "cNvGrpSpPr"),
                    new XElement(P + "nvPr")),
                new XElement(P + "grpSpPr",
                    new XElement(A + "xfrm",
                        new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                        new XElement(A + "ext", new XAttribute("cx", 0), new XAttribute("cy", 0)),
                        new XElement(A + "chOff", new XAttribute("x", 0), new XAttribute("y", 0)),
                        new XElement(A + "chExt", new XAttribute("cx", 0), new XAttribute("cy", 0)))));
        }

        /// <param name="wrap"> False keeps each paragraph on one line and lets the box grow when edited in PowerPoint </param>
        public void AddTextBox(RectangleF bounds, IEnumerable<PptxParagraph> paragraphs, bool wrap = true, string name = "TextBox")
        {
            var id = nextShapeId++;
            shapeTree.Add(new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvSpPr", new XAttribute("txBox", 1)),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    Transform(bounds),
                    PresetGeometry("rect"),
                    new XElement(A + "noFill")),
                TextBody(paragraphs, wrap, anchorCentre: false)));
        }

        /// <param name="lineColor"> RGB hex, or null for no outline </param>
        /// <param name="fillColor"> RGB hex, or null for no fill </param>
        public void AddRectangle(RectangleF bounds, string lineColor, double lineWidth = 0.25, bool dashed = false, string fillColor = null,
            IEnumerable<PptxParagraph> paragraphs = null, string name = "Rectangle")
        {
            var id = nextShapeId++;
            shapeTree.Add(new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvSpPr"),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    Transform(bounds),
                    PresetGeometry("rect"),
                    fillColor == null ? new XElement(A + "noFill") : SolidFill(fillColor),
                    Line(lineColor, lineWidth, dashed, arrowAtEnd: false)),
                TextBody(paragraphs ?? new[] { new PptxParagraph() }, wrap: true, anchorCentre: true)));
        }

        /// <summary> An unfilled ellipse outline, e.g. circling something on a picture </summary>
        public void AddEllipse(RectangleF bounds, string lineColor, double lineWidth, string name = "Oval")
        {
            var id = nextShapeId++;
            shapeTree.Add(new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvSpPr"),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    Transform(bounds),
                    PresetGeometry("ellipse"),
                    new XElement(A + "noFill"),
                    Line(lineColor, lineWidth, dashed: false, arrowAtEnd: false)),
                TextBody(new[] { new PptxParagraph() }, wrap: true, anchorCentre: true)));
        }

        /// <param name="arrowAtEnd"> Draws a triangular arrow head at the end point </param>
        public void AddLine(PointF start, PointF end, string color, double width, bool arrowAtEnd = false, string name = "Straight Connector")
        {
            var id = nextShapeId++;
            var bounds = RectangleF.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
            var transform = Transform(bounds);
            if (end.X < start.X) transform.Add(new XAttribute("flipH", 1));
            if (end.Y < start.Y) transform.Add(new XAttribute("flipV", 1));

            shapeTree.Add(new XElement(P + "cxnSp",
                new XElement(P + "nvCxnSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvCxnSpPr"),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    transform,
                    PresetGeometry(arrowAtEnd ? "straightConnector1" : "line"),
                    Line(color, width, dashed: false, arrowAtEnd: arrowAtEnd))));
        }

        public void AddPicture(byte[] png, RectangleF bounds, string name = "Picture")
        {
            var id = nextShapeId++;
            var relationshipId = document.AddImage(part, png);
            shapeTree.Add(new XElement(P + "pic",
                new XElement(P + "nvPicPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvPicPr", new XElement(A + "picLocks", new XAttribute("noChangeAspect", 1))),
                    new XElement(P + "nvPr")),
                new XElement(P + "blipFill",
                    new XElement(A + "blip", new XAttribute(R + "embed", relationshipId)),
                    new XElement(A + "stretch", new XElement(A + "fillRect"))),
                new XElement(P + "spPr",
                    Transform(bounds),
                    PresetGeometry("rect"))));
        }

        internal void Save()
        {
            var slide = new XDocument(new XElement(P + "sld",
                new XAttribute(XNamespace.Xmlns + "a", A.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName),
                new XAttribute(XNamespace.Xmlns + "p", P.NamespaceName),
                new XElement(P + "cSld", shapeTree),
                new XElement(P + "clrMapOvr", new XElement(A + "masterClrMapping"))));
            PptxDocument.Save(slide, part);
        }

        #region Element helpers

        static long Emu(double inches) => (long)Math.Round(inches * EmuPerInch);

        static XElement Transform(RectangleF bounds)
        {
            return new XElement(A + "xfrm",
                new XElement(A + "off", new XAttribute("x", Emu(bounds.X)), new XAttribute("y", Emu(bounds.Y))),
                new XElement(A + "ext", new XAttribute("cx", Emu(bounds.Width)), new XAttribute("cy", Emu(bounds.Height))));
        }

        static XElement PresetGeometry(string preset) => new XElement(A + "prstGeom", new XAttribute("prst", preset), new XElement(A + "avLst"));

        static XElement SolidFill(string color) => new XElement(A + "solidFill", new XElement(A + "srgbClr", new XAttribute("val", color)));

        static XElement Line(string color, double width, bool dashed, bool arrowAtEnd)
        {
            if (color == null) return new XElement(A + "ln", new XElement(A + "noFill"));
            return new XElement(A + "ln", new XAttribute("w", (long)Math.Round(width * EmuPerPoint)),
                SolidFill(color),
                dashed ? new XElement(A + "prstDash", new XAttribute("val", "dash")) : null,
                arrowAtEnd ? new XElement(A + "tailEnd", new XAttribute("type", "triangle")) : null);
        }

        static XElement TextBody(IEnumerable<PptxParagraph> paragraphs, bool wrap, bool anchorCentre)
        {
            return new XElement(P + "txBody",
                new XElement(A + "bodyPr",
                    new XAttribute("wrap", wrap ? "square" : "none"),
                    new XAttribute("rtlCol", 0),
                    anchorCentre ? new XAttribute("anchor", "ctr") : null,
                    wrap ? null : new XElement(A + "spAutoFit")),
                new XElement(A + "lstStyle"),
                paragraphs.Select(Paragraph));
        }

        static XElement Paragraph(PptxParagraph paragraph)
        {
            var alignment = paragraph.Alignment == PptxAlignment.Centre ? "ctr" : paragraph.Alignment == PptxAlignment.Right ? "r" : null;
            return new XElement(A + "p",
                alignment == null ? null : new XElement(A + "pPr", new XAttribute("algn", alignment)),
                paragraph.Runs.Select(run => new XElement(A + "r", RunProperties(run, "rPr"), new XElement(A + "t", run.Text))),
                //Keeps an empty paragraph's line height consistent with its runs' formatting
                paragraph.Runs.Count == 0 ? new XElement(A + "endParaRPr", new XAttribute("lang", "en-US")) : null);
        }

        static XElement RunProperties(PptxRun run, string elementName)
        {
            return new XElement(A + elementName,
                new XAttribute("lang", "en-US"),
                run.Size.HasValue ? new XAttribute("sz", (int)Math.Round(run.Size.Value * 100)) : null,
                run.Bold ? new XAttribute("b", 1) : null,
                run.Italic ? new XAttribute("i", 1) : null,
                new XAttribute("dirty", 0),
                run.Color == null ? null : SolidFill(run.Color),
                run.Font == null ? null : new XElement(A + "latin", new XAttribute("typeface", run.Font)),
                run.Font == null ? null : new XElement(A + "cs", new XAttribute("typeface", run.Font)));
        }

        #endregion
    }
}
