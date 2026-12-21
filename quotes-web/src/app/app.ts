import { Component } from '@angular/core';
import { QuoteListComponent } from './quotes/quote-list.component';

@Component({
  selector: 'app-root',
  imports: [QuoteListComponent],
  template: '<app-quote-list />',
})
export class App {}
