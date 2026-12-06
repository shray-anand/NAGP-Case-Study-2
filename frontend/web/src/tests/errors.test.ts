// toMessage, the one mapping of an error to text (FR-024, conventions rule 10).
import { describe, expect, it } from 'vitest';
import { GENERIC_ERROR, HTTP_STATUS } from '#lib/core/constants.ts';
import { ApiProblem, hasStatus, toMessage } from '#lib/core/errors.ts';

describe('toMessage', () => {
  it('shows the detail of a problem the service explained', () => {
    expect(toMessage(new ApiProblem(HTTP_STATUS.conflict, 'A team with this name already exists.'))).toBe(
      'A team with this name already exists.',
    );
  });

  it('adds the reference to the generic error when the service sent one', () => {
    expect(toMessage(new ApiProblem(HTTP_STATUS.serverError, GENERIC_ERROR, {}, 'corr-1'))).toBe(
      `${GENERIC_ERROR} (Reference: corr-1)`,
    );
  });

  it('shows the generic error alone without a reference', () => {
    expect(toMessage(new ApiProblem(0, GENERIC_ERROR))).toBe(GENERIC_ERROR);
  });

  it('shows the generic error for anything that is not a problem', () => {
    expect(toMessage(new Error('boom'))).toBe(GENERIC_ERROR);
    expect(toMessage('boom')).toBe(GENERIC_ERROR);
    expect(toMessage(null)).toBe(GENERIC_ERROR);
  });
});

describe('hasStatus', () => {
  it('matches a problem with the status and nothing else', () => {
    expect(hasStatus(new ApiProblem(HTTP_STATUS.forbidden, 'No.'), HTTP_STATUS.forbidden)).toBe(true);
    expect(hasStatus(new ApiProblem(HTTP_STATUS.notFound, 'No.'), HTTP_STATUS.forbidden)).toBe(false);
    expect(hasStatus(new Error('No.'), HTTP_STATUS.forbidden)).toBe(false);
  });
});
