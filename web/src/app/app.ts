import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { ConfirmDialog } from './shared/confirm';

@Component({ selector: 'app-root', imports: [RouterOutlet, ConfirmDialog], template: '<router-outlet /><v-confirm />' })
export class App {}
