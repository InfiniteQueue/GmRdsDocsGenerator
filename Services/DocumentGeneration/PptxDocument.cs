using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml.Linq;

namespace GmRdsDocsGenerator.Services.DocumentGeneration
{
    /// <summary>
    /// Writes a .pptx based on the embedded RDS template (slide master and header layout, no slides).
    /// Uses System.IO.Packaging rather than an OpenXML library, so the plugin needs no extra dependencies
    /// </summary>
    internal sealed class PptxDocument : IDisposable
    {
        public const string TemplateResource = "GmRdsDocsGenerator.Resources.RdsTemplate.pptx";

        internal static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        internal static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        internal static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        const string OfficeDocumentRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
        const string SlideRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
        const string SlideLayoutRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout";
        internal const string ImageRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
        const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";

        /// <summary> The template's header layout, which every RDS slide uses </summary>
        static readonly Uri HeaderLayoutUri = new Uri("/ppt/slideLayouts/slideLayout1.xml", UriKind.Relative);

        readonly Package package;
        readonly PackagePart presentationPart;
        readonly XDocument presentationXml;
        readonly List<PptxSlide> slides = new List<PptxSlide>();
        /// <summary> Where each image added is stored, keyed by the array itself </summary>
        readonly Dictionary<byte[], Uri> imageUris = new Dictionary<byte[], Uri>();

        PptxDocument(Package package)
        {
            this.package = package;
            var documentRel = package.GetRelationshipsByType(OfficeDocumentRelType).First();
            presentationPart = package.GetPart(PackUriHelper.ResolvePartUri(new Uri("/", UriKind.Relative), documentRel.TargetUri));
            presentationXml = Load(presentationPart);
        }

        /// <summary> Copies the template to the output path and opens it for editing. An existing file is overwritten </summary>
        public static PptxDocument CreateFromTemplate(string outputPath)
        {
            using (var template = Assembly.GetExecutingAssembly().GetManifestResourceStream(TemplateResource))
            {
                if (template == null) throw new InvalidOperationException($"Embedded resource {TemplateResource} not found");
                using (var file = File.Create(outputPath)) template.CopyTo(file);
            }
            return new PptxDocument(Package.Open(outputPath, FileMode.Open, FileAccess.ReadWrite));
        }

        /// <summary> Replaces {TOKEN} placeholders in the header layout's text, e.g. {ROBOT_NAME} </summary>
        public void FillHeader(IDictionary<string, string> tokens)
        {
            var layoutPart = package.GetPart(HeaderLayoutUri);
            var layoutXml = Load(layoutPart);
            foreach (var text in layoutXml.Descendants(A + "t"))
            {
                foreach (var token in tokens) text.Value = text.Value.Replace("{" + token.Key + "}", token.Value ?? string.Empty);
            }
            Save(layoutXml, layoutPart);
        }

        public void SetTitle(string title)
        {
            package.PackageProperties.Title = title;
            package.PackageProperties.Created = DateTime.Now;
            package.PackageProperties.Modified = DateTime.Now;
        }

        public PptxSlide AddSlide()
        {
            var slideUri = new Uri($"/ppt/slides/slide{slides.Count + 1}.xml", UriKind.Relative);
            var slidePart = package.CreatePart(slideUri, SlideContentType, CompressionOption.Normal);
            slidePart.CreateRelationship(PackUriHelper.GetRelativeUri(slideUri, HeaderLayoutUri), TargetMode.Internal, SlideLayoutRelType);

            var relationship = presentationPart.CreateRelationship(PackUriHelper.GetRelativeUri(presentationPart.Uri, slideUri), TargetMode.Internal, SlideRelType);
            SlideIdList().Add(new XElement(P + "sldId", new XAttribute("id", 256 + slides.Count), new XAttribute(R + "id", relationship.Id)));

            var slide = new PptxSlide(this, slidePart);
            slides.Add(slide);
            return slide;
        }

        /// <summary>
        /// Adds a PNG to the package and returns the relationship id the slide uses to reference it.
        /// The same image placed again, e.g. a screenshot shown twice, is stored once
        /// </summary>
        internal string AddImage(PackagePart slidePart, byte[] png)
        {
            if (!imageUris.TryGetValue(png, out var imageUri))
            {
                imageUri = new Uri($"/ppt/media/rds_image{imageUris.Count + 1}.png", UriKind.Relative);
                var imagePart = package.CreatePart(imageUri, "image/png", CompressionOption.NotCompressed);
                using (var stream = imagePart.GetStream(FileMode.Create, FileAccess.Write)) stream.Write(png, 0, png.Length);
                imageUris[png] = imageUri;
            }
            return slidePart.CreateRelationship(PackUriHelper.GetRelativeUri(slidePart.Uri, imageUri), TargetMode.Internal, ImageRelType).Id;
        }

        /// <summary> The template has no slides, so the list is created where the schema expects it: after the master lists, before the slide size </summary>
        XElement SlideIdList()
        {
            var root = presentationXml.Root;
            var list = root.Element(P + "sldIdLst");
            if (list != null) return list;

            list = new XElement(P + "sldIdLst");
            var precedingNames = new[] { "sldMasterIdLst", "notesMasterIdLst", "handoutMasterIdLst" };
            var preceding = root.Elements().LastOrDefault(x => x.Name.Namespace == P && precedingNames.Contains(x.Name.LocalName));
            if (preceding != null) preceding.AddAfterSelf(list);
            else root.AddFirst(list);
            return list;
        }

        public void Dispose()
        {
            foreach (var slide in slides) slide.Save();
            Save(presentationXml, presentationPart);
            package.Close();
        }

        internal static XDocument Load(PackagePart part)
        {
            using (var stream = part.GetStream(FileMode.Open, FileAccess.Read)) return XDocument.Load(stream);
        }

        internal static void Save(XDocument document, PackagePart part)
        {
            document.Declaration = new XDeclaration("1.0", "UTF-8", "yes");
            using (var stream = part.GetStream(FileMode.Create, FileAccess.Write))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                document.Save(writer, SaveOptions.DisableFormatting);
            }
        }
    }
}
