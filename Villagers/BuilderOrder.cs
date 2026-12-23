using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // #163. One order is one load: out of the chest, into the building, and what is left goes back.
            static readonly (string verb,string result,string site)[] BuilderOps = {
                ("gather","build","supply"), ("build","deposit","site")
            };
        }
    }
}
