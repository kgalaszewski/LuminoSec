import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { ArchitectureReviewService } from './architecture-review.service';
import { ArchitectureReviewResult } from './architecture-review.models';

// Keep in sync with ArchitectureReviewEndpoints.MaxDescriptionLength in the API.
// The API validates it anyway — this limit is only for a better user experience.
export const MAX_DESCRIPTION_LENGTH = 10_000;

@Component({
  selector: 'app-architecture-review',
  imports: [],
  templateUrl: './architecture-review.html',
  styleUrl: './architecture-review.scss',
})
export class ArchitectureReview {
  private readonly architectureReviewService = inject(ArchitectureReviewService);

  protected readonly maxDescriptionLength = MAX_DESCRIPTION_LENGTH;

  // Application-level example: ASVS covers these issues, so the demo shows the
  // knowledge base in action on the first click.
  protected readonly description = signal(
    'Angular SPA with a .NET REST API. Users log in with e-mail and password; passwords are stored as MD5 hashes. ' +
      'After login the API issues a JWT that the SPA keeps in localStorage, and backend services read the user id ' +
      'from the token without verifying its signature. Orders are fetched with GET /api/orders/{id} without checking ' +
      'that the order belongs to the caller.',
  );
  protected readonly descriptionLength = computed(() => this.description().length);
  protected readonly isAnalyzing = signal(false);
  protected readonly result = signal<ArchitectureReviewResult | null>(null);
  protected readonly errorMessage = signal<string | null>(null);

  protected onDescriptionInput(value: string): void {
    this.description.set(value);
  }

  protected runAnalysis(): void {
    this.isAnalyzing.set(true);
    this.errorMessage.set(null);
    this.result.set(null);

    this.architectureReviewService.analyze(this.description()).subscribe({
      next: (result) => {
        this.result.set(result);
        this.isAnalyzing.set(false);
      },
      error: (error: HttpErrorResponse) => {
        this.errorMessage.set(toErrorMessage(error));
        this.isAnalyzing.set(false);
      },
    });
  }
}

// 400 = our own input validation (show the API's message), 0 = API unreachable,
// anything else = server-side failure.
function toErrorMessage(error: HttpErrorResponse): string {
  if (error.status === 400) {
    const errors = (error.error as { errors?: Record<string, string[]> } | null)?.errors;
    const firstMessage = errors ? Object.values(errors).flat()[0] : undefined;
    return firstMessage ?? 'The architecture description is not valid.';
  }

  if (error.status === 0) {
    return 'Could not reach the LuminoSec API. Is it running locally?';
  }

  return 'The analysis failed. Please try again later.';
}
