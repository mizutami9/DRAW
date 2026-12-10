using System.Collections;
using System.Linq;
using DrawBody.Prototype;
using UnityEngine;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private IEnumerator ReviewTitlePalette()
        {
            stage.EnterTitle(); language = "ja"; LocalizationManager.SetLanguage(language);
            yield return new WaitForSecondsRealtime(1);
            var surfaces = Object.FindObjectsByType<TitleCrayonSurface>(FindObjectsSortMode.None);
            Need(surfaces.Length == 3, "title has exactly three crayon platforms");
            var colliders = surfaces.Select(s => s.SourceCollider).ToArray();
            Need(colliders.All(c => c != null), "every title surface retains its real box collider");
            var sizes = colliders.Select(c => c.size).ToArray();
            var positions = surfaces.Select(s => s.transform.position).ToArray();
            var current = Resources.Load<TitleCrayonSurfaceProfile>("UI/TitleRenewal/TitleMeadow");
            var previous = Resources.Load<TitleCrayonSurfaceProfile>("UI/TitleRenewal/CrayonSurface");
            Need(current != null && previous != null, "title-only palette and rollback profile exist");
            foreach (var surface in surfaces) surface.SetAppearance(previous);
            yield return Capture("title-floor-before");
            foreach (var surface in surfaces) surface.SetAppearance(current);
            yield return Capture("title-floor-after");
            for (int i = 0; i < surfaces.Length; i++)
            {
                Need(surfaces[i].SourceCollider == colliders[i] && colliders[i].size == sizes[i], "title collider identity and size unchanged " + i);
                Need(surfaces[i].transform.position == positions[i], "title platform position unchanged " + i);
            }
        }
    }
}
