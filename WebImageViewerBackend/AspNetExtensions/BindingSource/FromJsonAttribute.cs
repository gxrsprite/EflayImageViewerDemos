using Microsoft.AspNetCore.Mvc.ModelBinding;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ruifei.AspNetExtensions;

[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
public class FromJsonAttribute : Attribute, IBindingSourceMetadata
{
    public FromJsonAttribute()
    {

    }

    BindingSource IBindingSourceMetadata.BindingSource => MyBindingSource.Json;
}
