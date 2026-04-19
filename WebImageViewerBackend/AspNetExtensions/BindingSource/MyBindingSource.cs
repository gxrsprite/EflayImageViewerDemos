using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Ruifei.AspNetExtensions;

public class MyBindingSource
{
    public static readonly BindingSource Json = new BindingSource("Json", "Json", false, true);
}
