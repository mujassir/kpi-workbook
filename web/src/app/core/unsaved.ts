import { CanDeactivateFn } from '@angular/router';

/** A page with edits that are saved together: it says whether the user may leave (asking first when there are unsaved edits). */
export interface LeaveCheck { canLeave(): boolean | Promise<boolean>; }

/** canDeactivate for such pages: navigating away with unsaved edits asks first. */
export const unsavedGuard: CanDeactivateFn<LeaveCheck> = page => page.canLeave();
