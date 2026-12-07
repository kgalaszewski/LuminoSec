import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { ArchitectureReview, MAX_DESCRIPTION_LENGTH } from './architecture-review';
import { ArchitectureReviewResult } from './architecture-review.models';

describe('ArchitectureReview', () => {
  const analyzeUrl = `${environment.apiBaseUrl}/api/architecture-review/analyze`;

  let fixture: ComponentFixture<ArchitectureReview>;
  let http: HttpTestingController;
  let element: HTMLElement;

  const result: ArchitectureReviewResult = {
    securityScore: 35,
    securityRating: 'Critical',
    aiSummary: 'Passwords are hashed with MD5 (ASVS 11.4.2).',
    findings: ['Weak password hashing'],
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [ArchitectureReview],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();

    fixture = TestBed.createComponent(ArchitectureReview);
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  function runAnalysis(): void {
    element.querySelector('button')!.click();
    fixture.detectChanges();
  }

  it('sends the description and renders the result', () => {
    runAnalysis();

    const request = http.expectOne(analyzeUrl);
    expect(request.request.method).toBe('POST');
    expect(request.request.body.architectureDescription).toContain('MD5');
    request.flush(result);
    fixture.detectChanges();

    expect(element.querySelector('.result__score-value')?.textContent).toContain('35');
    expect(element.querySelector('.result__summary')?.textContent).toContain('ASVS 11.4.2');
    expect(element.querySelector('.result__findings')?.textContent).toContain('Weak password hashing');
  });

  it('always shows the AI disclaimer', () => {
    const disclaimer = element.querySelector('.disclaimer')?.textContent ?? '';

    expect(disclaimer).toContain('AI-generated');
    expect(disclaimer).toContain('OWASP ASVS 5.0');
    expect(disclaimer).toContain('does not replace a professional');
  });

  it('limits the description length and shows a counter', () => {
    const textarea = element.querySelector('textarea')!;

    expect(textarea.getAttribute('maxlength')).toBe(String(MAX_DESCRIPTION_LENGTH));
    expect(element.querySelector('.hint__counter')?.textContent).toContain(`/ ${MAX_DESCRIPTION_LENGTH}`);
  });

  it('disables the button when the description is empty', () => {
    const textarea = element.querySelector('textarea')!;
    textarea.value = '';
    textarea.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(element.querySelector('button')!.disabled).toBeTrue();
  });

  it('shows the validation message from the API on 400', () => {
    runAnalysis();

    http.expectOne(analyzeUrl).flush(
      { title: 'One or more validation errors occurred.', errors: { ArchitectureDescription: ['Too long.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    fixture.detectChanges();

    expect(element.querySelector('.error')?.textContent).toContain('Too long.');
  });

  it('says the API is unreachable only on a network error', () => {
    runAnalysis();

    http.expectOne(analyzeUrl).error(new ProgressEvent('error'), { status: 0 });
    fixture.detectChanges();

    expect(element.querySelector('.error')?.textContent).toContain('Could not reach the LuminoSec API');
  });

  it('shows a generic message on a server error', () => {
    runAnalysis();

    http.expectOne(analyzeUrl).flush(null, { status: 500, statusText: 'Server Error' });
    fixture.detectChanges();

    expect(element.querySelector('.error')?.textContent).toContain('The analysis failed');
  });

  // Model output is untrusted: it must be displayed as text, never as HTML.
  it('renders HTML from the model as plain text', () => {
    runAnalysis();

    http.expectOne(analyzeUrl).flush({ ...result, aiSummary: '<img src=x onerror="alert(1)"><b>bold</b>' });
    fixture.detectChanges();

    const summary = element.querySelector('.result__summary')!;
    expect(summary.querySelector('img')).toBeNull();
    expect(summary.querySelector('b')).toBeNull();
    expect(summary.textContent).toContain('<img src=x');
  });
});
