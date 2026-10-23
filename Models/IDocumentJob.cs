namespace GmRdsDocsGenerator.Models
{
    /// <summary> What a robot's document plan is built from: the values printed in the header and the categorised document view </summary>
    internal interface IDocumentJob
    {
        MainDataModel MainData { get; }
        ViewStateManager ViewStates { get; }
    }
}
