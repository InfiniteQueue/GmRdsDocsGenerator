using GmRdsDocsGenerator.Models.DocumentPlan;

namespace GmRdsDocsGenerator.Models
{
    /// <summary> What a robot's document plan is built from: the values printed in the header and the categorised document view </summary>
    internal interface IDocumentJob
    {
        MainDataModel MainData { get; }
        ViewStateManager ViewStates { get; }
        /// <summary> Measures the tooling once for all the job's user frame slides, however often its plan is rebuilt </summary>
        ToolingScan ToolingScan { get; }
    }
}
