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
            AddShape(bounds, new XElement(P + "sp",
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
        /// <returns> The rectangle's shape id, for gluing lines to it. Its sites are 0 top, 1 left, 2 bottom and 3 right </returns>
        public int AddRectangle(RectangleF bounds, string lineColor, double lineWidth = 0.25, bool dashed = false, string fillColor = null,
            IEnumerable<PptxParagraph> paragraphs = null, string name = "Rectangle")
        {
            var id = nextShapeId++;
            AddShape(bounds, new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvSpPr"),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    Transform(bounds),
                    PresetGeometry("rect"),
                    fillColor == null ? new XElement(A + "noFill") : SolidFill(fillColor),
                    Line(lineColor, lineWidth, dashed, arrowAtEnd: false, arrowAtStart: false)),
                TextBody(paragraphs ?? new[] { new PptxParagraph() }, wrap: true, anchorCentre: true)));
            return id;
        }

        /// <summary> An ellipse outline, e.g. circling something on a picture, or a dot when filled </summary>
        /// <param name="fillColor"> RGB hex, or null for no fill </param>
        /// <returns> The ellipse's shape id, for gluing lines to it. Its sites go anticlockwise from 0 at the top, every 45° </returns>
        public int AddEllipse(RectangleF bounds, string lineColor, double lineWidth, string name = "Oval", string fillColor = null)
        {
            var id = nextShapeId++;
            AddShape(bounds, new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvSpPr"),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    Transform(bounds),
                    PresetGeometry("ellipse"),
                    fillColor == null ? new XElement(A + "noFill") : SolidFill(fillColor),
                    Line(lineColor, lineWidth, dashed: false, arrowAtEnd: false, arrowAtStart: false)),
                TextBody(new[] { new PptxParagraph() }, wrap: true, anchorCentre: true)));
            return id;
        }

        /// <param name="arrowAtEnd"> Draws a triangular arrow head at the end point </param>
        /// <param name="arrowAtStart"> Draws one at the start point too, e.g. for a dimension </param>
        /// <param name="startConnection">
        /// A shape and connection site to glue the start to, so it follows when that shape is moved in PowerPoint. A line's site 0 is its start and site 1 its end.
        /// The start should already be on the site, as PowerPoint only moves it there once the shape is moved
        /// </param>
        /// <returns> The line's shape id, e.g. for gluing other lines to it </returns>
        public int AddLine(PointF start, PointF end, string color, double width, bool arrowAtEnd = false, string name = "Straight Connector",
            bool arrowAtStart = false, (int Shape, int Site)? startConnection = null, (int Shape, int Site)? endConnection = null)
        {
            var id = nextShapeId++;
            var bounds = RectangleF.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
            var transform = Transform(bounds);
            if (end.X < start.X) transform.Add(new XAttribute("flipH", 1));
            if (end.Y < start.Y) transform.Add(new XAttribute("flipV", 1));
            var connector = arrowAtEnd || arrowAtStart || startConnection != null || endConnection != null;

            AddShape(bounds, new XElement(P + "cxnSp",
                new XElement(P + "nvCxnSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvCxnSpPr", Connection("stCxn", startConnection), Connection("endCxn", endConnection)),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    transform,
                    PresetGeometry(connector ? "straightConnector1" : "line"),
                    Line(color, width, dashed: false, arrowAtEnd: arrowAtEnd, arrowAtStart: arrowAtStart))));
            return id;
        }

        /// <summary>
        /// A straight line written as a shape rather than a connector, for other lines to be glued to. PowerPoint won't let a connector's ends be dragged
        /// while another connector is glued to it, but resizes a shape and moves what's glued to it. Site 0 is its start and site 1 its end
        /// </summary>
        /// <returns> The line's shape id, for gluing other lines to it </returns>
        public int AddLineShape(PointF start, PointF end, string color, double width, string name = "Line")
        {
            var id = nextShapeId++;
            var bounds = RectangleF.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
            var transform = Transform(bounds);
            if (end.X < start.X) transform.Add(new XAttribute("flipH", 1));
            if (end.Y < start.Y) transform.Add(new XAttribute("flipV", 1));

            AddShape(bounds, new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvSpPr"),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    transform,
                    PresetGeometry("line"),
                    Line(color, width, dashed: false, arrowAtEnd: false, arrowAtStart: false))));
            return id;
        }

        /// <summary> An arc of a circle drawn clockwise from startAngle to endAngle, e.g. marking an angle. Its ends can be dragged round it in PowerPoint </summary>
        /// <param name="startAngle"> Degrees clockwise from the slide's right, as PowerPoint measures them </param>
        public void AddArc(PointF centre, float radius, double startAngle, double endAngle, string color, double width, bool arrows, string name = "Arc")
        {
            var id = nextShapeId++;
            var bounds = new RectangleF(centre.X - radius, centre.Y - radius, radius * 2, radius * 2);
            AddShape(bounds, new XElement(P + "sp",
                new XElement(P + "nvSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvSpPr"),
                    new XElement(P + "nvPr")),
                new XElement(P + "spPr",
                    Transform(bounds),
                    new XElement(A + "prstGeom", new XAttribute("prst", "arc"),
                        new XElement(A + "avLst", Adjustment("adj1", startAngle), Adjustment("adj2", endAngle))),
                    new XElement(A + "noFill"),
                    Line(color, width, dashed: false, arrowAtEnd: arrows, arrowAtStart: arrows))));
        }

        /// <summary>
        /// Shapes added until the returned scope is disposed are grouped, inside the group that was open when this was called if there is one.
        /// An empty group isn't added
        /// </summary>
        public IDisposable BeginGroup(string name)
        {
            var id = nextShapeId++;
            var group = new ShapeGroup(new XElement(P + "grpSp",
                new XElement(P + "nvGrpSpPr",
                    new XElement(P + "cNvPr", new XAttribute("id", id), new XAttribute("name", $"{name} {id}")),
                    new XElement(P + "cNvGrpSpPr"),
                    new XElement(P + "nvPr"))));
            groups.Push(group);
            return new GroupScope(this, group);
        }

        void EndGroup(ShapeGroup group)
        {
            if (groups.Count == 0 || groups.Peek() != group) throw new InvalidOperationException("Groups must be ended in the reverse of the order they were begun");
            groups.Pop();
            if (!(group.Bounds is RectangleF bounds)) return;

            //The child space is the group's own space on the slide, so the shapes in it keep their positions
            var transform = Transform(bounds);
            transform.Add(new XElement(A + "chOff", new XAttribute("x", Emu(bounds.X)), new XAttribute("y", Emu(bounds.Y))),
                new XElement(A + "chExt", new XAttribute("cx", Emu(bounds.Width)), new XAttribute("cy", Emu(bounds.Height))));
            group.Element.Element(P + "nvGrpSpPr").AddAfterSelf(new XElement(P + "grpSpPr", transform));
            AddShape(bounds, group.Element);
        }

        /// <summary>
        /// Moves a shape back to just behind another in the same group, e.g. a connector behind the line it's glued to,
        /// so the handle where their ends meet is the line's. Shapes are otherwise stacked in the order they're added
        /// </summary>
        public void MoveBehind(int shapeId, int otherShapeId)
        {
            var shape = ShapeElement(shapeId);
            var other = ShapeElement(otherShapeId);
            if (shape.Parent != other.Parent) throw new InvalidOperationException("Only shapes in the same group can be restacked");
            shape.Remove();
            other.AddBeforeSelf(shape);
        }

        /// <summary> A shape on the slide or in a group still being built </summary>
        XElement ShapeElement(int id)
        {
            var containers = new[] { shapeTree }.Concat(groups.Select(x => x.Element));
            return containers.SelectMany(x => x.Descendants(P + "cNvPr"))
                .FirstOrDefault(x => (int)x.Attribute("id") == id)?.Parent?.Parent
                ?? throw new ArgumentException($"No shape with id {id}");
        }

        /// <summary> Adds a shape to the open group, or to the slide when there's none </summary>
        void AddShape(RectangleF bounds, XElement shape)
        {
            if (groups.Count == 0)
            {
                shapeTree.Add(shape);
                return;
            }
            var group = groups.Peek();
            group.Element.Add(shape);
            group.Bounds = group.Bounds is RectangleF existing ? RectangleF.Union(existing, bounds) : bounds;
        }

        readonly Stack<ShapeGroup> groups = new Stack<ShapeGroup>();

        sealed class ShapeGroup
        {
            public ShapeGroup(XElement element) { Element = element; }
            public XElement Element { get; }
            /// <summary> Around the shapes in it so far, or null while it's empty </summary>
            public RectangleF? Bounds { get; set; }
        }

        sealed class GroupScope : IDisposable
        {
            readonly PptxSlide slide;
            readonly ShapeGroup group;
            bool ended;

            public GroupScope(PptxSlide slide, ShapeGroup group)
            {
                this.slide = slide;
                this.group = group;
            }

            public void Dispose()
            {
                if (ended) return;
                ended = true;
                slide.EndGroup(group);
            }
        }

        public void AddPicture(byte[] png, RectangleF bounds, string name = "Picture")
        {
            var id = nextShapeId++;
            var relationshipId = document.AddImage(part, png);
            AddShape(bounds, new XElement(P + "pic",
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

        /// <summary> An angle adjustment of a preset shape, e.g. where an arc starts </summary>
        static XElement Adjustment(string name, double degrees)
        {
            var normalised = (degrees % 360 + 360) % 360;
            return new XElement(A + "gd", new XAttribute("name", name), new XAttribute("fmla", $"val {(long)Math.Round(normalised * 60000)}"));
        }

        static XElement Connection(string elementName, (int Shape, int Site)? connection) =>
            connection.HasValue ? new XElement(A + elementName, new XAttribute("id", connection.Value.Shape), new XAttribute("idx", connection.Value.Site)) : null;

        static XElement SolidFill(string color) => new XElement(A + "solidFill", new XElement(A + "srgbClr", new XAttribute("val", color)));

        static XElement Line(string color, double width, bool dashed, bool arrowAtEnd, bool arrowAtStart)
        {
            if (color == null) return new XElement(A + "ln", new XElement(A + "noFill"));
            return new XElement(A + "ln", new XAttribute("w", (long)Math.Round(width * EmuPerPoint)),
                SolidFill(color),
                dashed ? new XElement(A + "prstDash", new XAttribute("val", "dash")) : null,
                arrowAtStart ? new XElement(A + "headEnd", new XAttribute("type", "triangle")) : null,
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
