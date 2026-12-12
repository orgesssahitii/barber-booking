import { describe, expect, it } from 'vitest'
import { moveItem } from './galleryOrder'

describe('moveItem', () => {
  it('moves up and down', () => {
    expect(moveItem([1, 2, 3, 4], 2, 1)).toEqual([1, 3, 2, 4])
    expect(moveItem([1, 2, 3, 4], 0, 3)).toEqual([2, 3, 4, 1])
    expect(moveItem([1, 2, 3, 4], 3, 0)).toEqual([4, 1, 2, 3])
  })

  it('keeps the list when the move goes nowhere', () => {
    expect(moveItem([1, 2, 3], 0, -1)).toEqual([1, 2, 3])
    expect(moveItem([1, 2, 3], 2, 5)).toEqual([1, 2, 3])
    expect(moveItem([1, 2, 3], 7, 0)).toEqual([1, 2, 3])
  })

  it('drops a dragged card in the place of the card under the pointer', () => {
    expect(moveItem([1, 2, 3, 4], 0, 2)).toEqual([2, 3, 1, 4])
    expect(moveItem([1, 2, 3, 4], 3, 1)).toEqual([1, 4, 2, 3])
  })
})
