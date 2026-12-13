using GitHub.Copilot;
using Microsoft.Extensions.AI;
using UglyToad.PdfPig;

namespace PluginDir.Services;

/// <summary>Copilot tools that read the sample health record PDF in the Files folder.</summary>
public static class HealthRecordTools
{
    private static readonly string PdfPath = Path.Combine(AppContext.BaseDirectory, "Files", "patient-record-HRS-10042.pdf");

    public static readonly string[] Names = ["read_health_record_text", "extract_health_record_images"];

    /// <param name="userDirectory">CopilotDir/&lt;email&gt;; extracted images are saved here so the view tool can open them.</param>
    public static List<AIFunctionDeclaration> Build(string userDirectory)
    {
        var toolOptions = new CopilotToolOptions
        {
            SkipPermission = true,
            Defer = CopilotToolDefer.Never,
        };

        return
        [
            CopilotTool.DefineTool(
                () =>
                {
                    using var pdf = PdfDocument.Open(PdfPath);
                    return pdf.GetPages().Select(page => $"--- Page {page.Number} ---\n{page.Text}").ToArray();
                },
                toolOptions,
                new AIFunctionFactoryOptions
                {
                    Name = "read_health_record_text",
                    Description = "Read the text of the patient's health record (identity, diagnoses, allergies, labs, medications).",
                }),

            CopilotTool.DefineTool(
                () =>
                {
                    var imagesDirectory = Directory.CreateDirectory(Path.Combine(userDirectory, "images")).FullName;
                    var savedPaths = new List<string>();

                    using var pdf = PdfDocument.Open(PdfPath);
                    foreach (var page in pdf.GetPages())
                    {
                        var index = 0;
                        foreach (var image in page.GetImages())
                        {
                            var isPng = image.TryGetPng(out var png);
                            var path = Path.Combine(imagesDirectory, $"page{page.Number}-image{++index}.{(isPng ? "png" : "jpg")}");
                            File.WriteAllBytes(path, isPng ? png! : image.RawBytes.ToArray());
                            savedPaths.Add(path);
                        }
                    }
                    return savedPaths;
                },
                toolOptions,
                new AIFunctionFactoryOptions
                {
                    Name = "extract_health_record_images",
                    Description = "Extract the images (patient photo, ECG strip) from the patient's health record. Returns file paths the view tool can open.",
                }),
        ];
    }
}
