use wallpaper_align_core::{Error, Frame, View, render};
fn rgb(w: i32, h: i32) -> Frame {
    Frame {
        width: w,
        height: h,
        stride: w * 3,
        channels: 3,
    }
}
fn run(data: &[u8], s: Frame, d: Frame, v: View) -> Vec<u8> {
    let mut result = vec![255; d.len_bytes().unwrap()];
    render(data, s, &mut result, d, v).unwrap();
    result
}
#[test]
fn identity_with_padded_rows() {
    let f = Frame {
        stride: 8,
        ..rgb(2, 2)
    };
    let input = [1, 2, 3, 4, 5, 6, 99, 99, 7, 8, 9, 10, 11, 12, 99, 99];
    assert_eq!(
        run(&input, f, f, View::full(2, 2)),
        [1, 2, 3, 4, 5, 6, 0, 0, 7, 8, 9, 10, 11, 12, 0, 0]
    );
}
#[test]
fn alpha_is_composited_on_black() {
    let src = Frame {
        channels: 4,
        stride: 12,
        ..rgb(3, 1)
    };
    assert_eq!(
        run(
            &[255, 255, 255, 0, 255, 0, 0, 128, 0, 0, 255, 255],
            src,
            rgb(3, 1),
            View::full(3, 1)
        ),
        [0, 0, 0, 128, 0, 0, 0, 0, 255]
    );
}
#[test]
fn monitors_match_continuous_canvas() {
    let s = rgb(1024, 500);
    let input: Vec<u8> = (0..s.len_bytes().unwrap())
        .map(|i| (i * 31 + i / 17) as u8)
        .collect();
    for fit in 0..=2 {
        let canvas = View {
            fit,
            zoom: 1.15,
            horizontal: 0.12,
            vertical: 0.35,
            ..View::full(803, 381)
        };
        let big = run(&input, s, rgb(803, 381), canvas);
        for (left, top) in [(0, 0), (412, 31)] {
            let v = View {
                left,
                top,
                width: 391,
                height: 350,
                ..canvas
            };
            let part = run(&input, s, rgb(391, 350), v);
            for (y, row) in part.as_chunks::<{ 391 * 3 }>().0.iter().enumerate() {
                let start = ((y + top as usize) * 803 + left as usize) * 3;
                assert!(
                    row.iter()
                        .zip(&big[start..])
                        .all(|(a, b)| a.abs_diff(*b) <= 1)
                );
            }
        }
    }
}
#[test]
fn fit_and_center_leave_black_bars() {
    let input = [92; 6];
    for fit in [1, 2] {
        let v = View {
            fit,
            ..View::full(2, 3)
        };
        assert_eq!(
            run(&input, rgb(2, 1), rgb(2, 3), v),
            [[0; 6], input, [0; 6]].concat()
        );
    }
}
#[test]
fn fill_covers_shift_and_extreme_zoom() {
    for horizontal in [-1.5, -0.25, 0., 0.25, 1.5] {
        let v = View {
            horizontal,
            zoom: 4.,
            vertical: 1.,
            ..View::full(99, 127)
        };
        assert!(
            run(&[254; 21], rgb(7, 1), rgb(99, 127), v)
                .iter()
                .all(|x| *x == 254)
        );
    }
}
#[test]
fn downsample_rejects_aliasing() {
    let src = rgb(256, 256);
    let pixels: Vec<u8> = (0..src.len_bytes().unwrap())
        .map(|i| if (i / 3 + i / 768) % 2 == 0 { 0 } else { 255 })
        .collect();
    let out = run(&pixels, src, rgb(9, 9), View::full(9, 9));
    assert!(out.iter().all(|v| v.abs_diff(128) <= 1));
}
#[test]
fn edits_respect_bgr_order() {
    let f = rgb(1, 1);
    let base = View::full(1, 1);
    let r = |view| run(&[0, 0, 255], f, f, view);
    assert_eq!(
        r(View {
            saturation: -100,
            ..base
        }),
        [54, 54, 54]
    );
    assert_eq!(
        r(View {
            contrast: -100,
            ..base
        }),
        [128, 128, 128]
    );
    assert_eq!(
        r(View {
            brightness: -100,
            ..base
        }),
        [0, 0, 128]
    );
    assert_eq!(
        run(
            &[100; 3],
            f,
            f,
            View {
                warmth: 100,
                ..base
            }
        ),
        [36, 100, 164]
    );
}
#[test]
fn invalid_buffers_and_geometry_are_rejected() {
    let f = rgb(1, 1);
    let base = View::full(1, 1);
    assert_eq!(render(&[0; 2], f, &mut [0; 3], f, base), Err(Error::Buffer));
    assert_eq!(Frame { stride: -4, ..f }.len_bytes(), None);
    for v in [
        View {
            left: i32::MAX,
            ..base
        },
        View {
            zoom: f32::NAN,
            ..base
        },
        View { fit: 3, ..base },
        View { width: 0, ..base },
    ] {
        assert_eq!(render(&[0; 3], f, &mut [0; 3], f, v), Err(Error::View));
    }
}
