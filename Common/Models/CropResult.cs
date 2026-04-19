using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


public unsafe struct CropResult
{
    public byte* Image;
    public byte* Alpha;
}