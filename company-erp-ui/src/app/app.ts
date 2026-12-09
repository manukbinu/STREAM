import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { ToastHost } from '@erp/ui';

/**
 * The application: whichever page the router chose, and the one place toasts appear, over everything.
 *
 * The toast host is loaded when the browser is idle, not with the application: the sign-in page needs none of the component library
 * until the person types, and a toast cannot come before the first thing they do.
 */
@Component({
  selector: 'erp-root',
  imports: [RouterOutlet, ToastHost],
  template: `
    <router-outlet />
    @defer (on idle) {
      <erp-toast-host />
    }
  `,
})
export class App {}
