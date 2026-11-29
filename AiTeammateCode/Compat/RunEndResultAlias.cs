// 0.113 wrapped the run that RunManager.OnEnded hands back in PostRunProgressUpdateResult (it also
// carries success / ascension numbers); 0.107.1 / 0.111.x return the SerializableRun itself. The patch
// binds __result by name, so the declared type has to match the target's return type per variant — an
// alias keeps RunReviewPatch source-identical and the version split inside Compat/.
#if STS2_API_0_113_OR_LATER
global using RunEndResult = MegaCrit.Sts2.Core.Entities.Save.PostRunProgressUpdateResult;
#else
global using RunEndResult = MegaCrit.Sts2.Core.Saves.SerializableRun;
#endif
