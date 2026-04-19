public class OpenImageRequest
{
    public Guid ReportID { get; set; }
    public int IAID { get; set; }
    public int SwathID { get; set; }
    public int StartX { get; set; }
    public int EndX { get; set; }
    public LightRoadType LightMode { get; set; }
}