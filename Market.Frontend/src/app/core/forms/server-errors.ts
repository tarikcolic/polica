import { HttpErrorResponse } from '@angular/common/http';
import { FormGroup } from '@angular/forms';
import { TranslateService } from '@ngx-translate/core';
import { getErrorMessage } from '../interceptors/error-logging-interceptor.service';
import { ErrorDto } from '../models/error-dto';

/**
 * Prikazuje grešku sa backenda u reaktivnoj formi.
 *
 * 1) Za svaku stavku iz ErrorDto.errors postavlja grešku { server: poruka } na kontrolu
 *    čija putanja odgovara polju (camelCase, npr. "name" ili "items[0].quantity").
 *    Polja kojih nema u formi se preskaču – njihova poruka je ionako u ErrorDto.message.
 * 2) Vraća opštu poruku (ErrorDto.message) koju komponenta prikaže u formi.
 *
 * Greška "server" nestaje čim korisnik promijeni vrijednost kontrole
 * (Angular tada ponovo pokreće validatore).
 *
 * Primjer (komponenta):
 *   error: (err) => this.stopLoading(applyServerErrors(this.form, err, this.translate))
 *
 * Polica (#5): `translate` is passed on to getErrorMessage(), which translates the general message
 * when the server sends none (e.g. the API is not running).
 *
 * Primjer (template, uz mat-error):
 *   @if (form.get('name')?.hasError('server')) {
 *     <mat-error>{{ form.get('name')?.getError('server') }}</mat-error>
 *   }
 *
 * Polica (#12): `renames` maps the LAST part of a server field name to the form's control name, for a control that
 * is named differently from the API field. Example: a purchase order line sends "medicationId", but the form's
 * control is "medication" (it holds the picked autocomplete option), so
 *   applyServerErrors(this.form, err, this.translate, { medicationId: 'medication' })
 * puts "items[1].medicationId" under the control "items.1.medication".
 */
export function applyServerErrors(
  form: FormGroup,
  error: HttpErrorResponse,
  translate: TranslateService,
  renames: Record<string, string> = {}
): string {
  const fieldErrors = (error.error as Partial<ErrorDto> | null)?.errors;

  if (Array.isArray(fieldErrors)) {
    // ako backend vrati više poruka za isto polje, prikazujemo ih zajedno
    const messagesByPath = new Map<string, string[]>();

    for (const fieldError of fieldErrors) {
      if (!fieldError?.field || !fieldError.message) {
        continue;
      }
      const path = renameLastSegment(toControlPath(fieldError.field), renames);
      messagesByPath.set(path, [...(messagesByPath.get(path) ?? []), fieldError.message]);
    }

    messagesByPath.forEach((messages, path) => {
      const control = form.get(path);
      if (!control) {
        return; // polje ne postoji u formi
      }
      control.setErrors({ ...(control.errors ?? {}), server: messages.join(' ') });
      control.markAsTouched(); // da se mat-error odmah prikaže
    });
  }

  return getErrorMessage(error, translate);
}

/**
 * "items[0].quantity" → "items.0.quantity" (format koji razumije FormGroup.get()).
 */
function toControlPath(field: string): string {
  return field.replace(/\[(\d+)\]/g, '.$1');
}

/**
 * Polica (#12): "items.1.medicationId" with { medicationId: 'medication' } → "items.1.medication".
 * Only the last segment is looked up; a path without a matching entry stays as it is.
 */
function renameLastSegment(path: string, renames: Record<string, string>): string {
  const segments = path.split('.');
  const last = segments[segments.length - 1];
  segments[segments.length - 1] = renames[last] ?? last;
  return segments.join('.');
}
