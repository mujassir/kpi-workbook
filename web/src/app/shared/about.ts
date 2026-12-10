import { Component, ViewEncapsulation, input, model } from '@angular/core';
import { Icon } from './icon';

/** The "How … is used" button of a settings page: opens and closes the page's <v-about> panel. */
@Component({
  selector: 'v-about-btn',
  imports: [Icon],
  template: `
    <button class="btn about-btn" type="button" (click)="open.set(!open())" [class.on]="open()" [attr.aria-expanded]="open()" [attr.aria-controls]="panel()">
      <v-icon [name]="icon()" [size]="16" /> {{ label() }}
    </button>`,
  styles: `
    :host { display: inline-flex; }
    .about-btn { display: inline-flex; align-items: center; gap: 6px; }
    .about-btn.on { border-color: var(--accent); color: var(--accent-strong); background: var(--accent-soft); }`,
})
export class AboutButton {
  label = input.required<string>();
  icon = input('info');
  /** The id of the panel it opens. */
  panel = input('about');
  open = model(false);
}

/**
 * The explanation a settings page opens with its <v-about-btn>: what the setting does and what happens without it.
 * Write the content as h3, p, ul / ol; the panel styles them.
 */
@Component({
  selector: 'v-about',
  imports: [Icon],
  encapsulation: ViewEncapsulation.None,
  template: `
    @if (open()) {
      <section class="card about-panel" [id]="panel()" [attr.aria-label]="heading()">
        <div class="about-head"><h2><v-icon name="info" [size]="18" /> {{ heading() }}</h2>
          <button class="icon" type="button" (click)="open.set(false)" aria-label="Close" title="Close"><v-icon name="close" [size]="16" /></button></div>
        <ng-content />
      </section>
    }`,
  styles: `
    v-about { display: block; }
    .about-panel { margin-bottom: 16px; font-size: 13.5px; line-height: 1.55; color: var(--text-2); background: linear-gradient(180deg, var(--accent-softer), transparent 120px), var(--surface); border-color: color-mix(in srgb, var(--accent) 25%, var(--border)); }
    .about-panel .about-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
    .about-panel h2 { margin: 0; display: flex; align-items: center; gap: 10px; color: var(--text); }
    .about-panel h2 v-icon { color: var(--accent); }
    .about-panel .about-head .icon { display: grid; place-items: center; width: 30px; height: 30px; border-radius: 8px; border: 1px solid transparent; background: none; color: var(--text-3); cursor: pointer; }
    .about-panel .about-head .icon:hover { background: var(--surface-hover); color: var(--text); border-color: var(--border); }
    .about-panel h3 { margin: 14px 0 4px; font-size: 14px; color: var(--text); }
    .about-panel p { margin: 6px 0; }
    .about-panel ul, .about-panel ol { margin: 4px 0 8px; padding-left: 22px; }
    .about-panel li { margin: 2px 0; }
    .about-panel .faint { color: var(--text-3); }`,
})
export class AboutPanel {
  heading = input.required<string>();
  panel = input('about');
  open = model(false);
}

export const ABOUT = [AboutButton, AboutPanel] as const;
