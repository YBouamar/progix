using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

public class LecturePoutre : ILecturePoutre
{
    public PoutreLueFichier Lire(string rtf) => LectureAdapt.Poutre(rtf);
}
