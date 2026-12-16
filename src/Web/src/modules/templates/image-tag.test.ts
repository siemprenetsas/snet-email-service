import { describe, expect, it } from 'vitest'
import { imageTag } from './image-tag'

describe('imageTag', () => {
  it('escapa la URL y el texto alternativo', () => {
    expect(
      imageTag({
        url: 'https://cdn.test/a.png?x=1&y=2',
        fileName: 'Logo "Acme" <1>.png',
      }),
    ).toBe(
      '<img src="https://cdn.test/a.png?x=1&amp;y=2" alt="Logo &quot;Acme&quot; &lt;1&gt;" style="display:block;max-width:100%;height:auto;border:0;" />',
    )
  })
})
