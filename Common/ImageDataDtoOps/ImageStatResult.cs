namespace Ruifei.ImageDtoOps
{
    public class ImageStatResult
    {
        public double Mean { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public int MinX { get; set; }
        public int MinY { get; set; }
        public int MaxX { get; set; }
        public int MaxY { get; set; }

        public override string ToString()
        {
            return $"Min={Min}, Max={Max}, MinLoc=({MinX},{MinY}), MaxLoc=({MaxX},{MaxY}), Mean={Mean}";
        }
    }
}
