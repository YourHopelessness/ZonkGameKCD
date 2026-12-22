namespace ZonkGameCore.ApiUtils
{
    /// <summary>
    /// The response is returned as is, without <see cref="ApiResponseModel"/>.
    /// Needed where the format is set by a standard, such as OAuth 2.0
    /// </summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public class RawResponseAttribute : Attribute;
}
