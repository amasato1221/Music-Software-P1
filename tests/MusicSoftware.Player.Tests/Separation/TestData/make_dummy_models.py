"""パート分離テスト用の小さな ONNX モデルを作る（本物の HTDemucs と同じ入出力の形）。

本物: 入力 mix [1, 2, 343980] → 出力 stems [1, 4, 2, 343980]
dummy_ok.onnx: 区間の長さを 1024 にし、各パート = mix × 係数（0.1, 0.2, 0.3, 0.4）にしたもの。
ほかは形の確認（OnnxStemModel.Validate）のための、入出力の形だけが違うモデル（出力は定数）。
作り直すとき: pip install onnx を入れてから python make_dummy_models.py
"""
import onnx
from onnx import TensorProto, helper, numpy_helper
import numpy as np

N = 1024
F = TensorProto.FLOAT
D = TensorProto.DOUBLE


def save(path, nodes, inputs, outputs, inits):
    graph = helper.make_graph(nodes, "dummy_stems", inputs, outputs, initializer=inits)
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", 17)])
    model.ir_version = 8
    onnx.checker.check_model(model)
    onnx.save(model, path)


def build_ok(path):
    """各パート = mix × 係数"""
    weights = np.array([0.1, 0.2, 0.3, 0.4], dtype=np.float32).reshape(1, 4, 1, 1)
    save(
        path,
        [helper.make_node("Unsqueeze", ["mix", "axes"], ["mix4"]), helper.make_node("Mul", ["mix4", "w"], ["stems"])],
        [helper.make_tensor_value_info("mix", F, [1, 2, N])],
        [helper.make_tensor_value_info("stems", F, [1, 4, 2, N])],
        [numpy_helper.from_array(weights, "w"), numpy_helper.from_array(np.array([1], dtype=np.int64), "axes")],
    )


def build_shape(path, in_name="mix", in_type=F, in_shape=(1, 2, N), out_name="stems", out_type=F, out_shape=(1, 4, 2, N)):
    """出力は入力と関係のない定数（形を確かめるだけ）"""
    value = helper.make_tensor("v", out_type, [1], [0.0])
    save(
        path,
        [helper.make_node("ConstantOfShape", ["shape"], [out_name], value=value)],
        [helper.make_tensor_value_info(in_name, in_type, list(in_shape))],
        [helper.make_tensor_value_info(out_name, out_type, list(out_shape))],
        [numpy_helper.from_array(np.array(out_shape, dtype=np.int64), "shape")],
    )


build_ok("dummy_ok.onnx")
build_shape("dummy_3stems.onnx", out_shape=(1, 3, 2, N))
build_shape("dummy_noinput.onnx", in_name="x")
build_shape("dummy_doubleinput.onnx", in_type=D)
build_shape("dummy_nooutput.onnx", out_name="y")
build_shape("dummy_doubleoutput.onnx", out_type=D)
build_shape("dummy_rank2input.onnx", in_shape=(2, N))
build_shape("dummy_mono.onnx", in_shape=(1, 1, N), out_shape=(1, 4, 1, N))
build_shape("dummy_dynamic.onnx", in_shape=(1, 2, "n"))
build_shape("dummy_rank3output.onnx", out_shape=(4, 2, N))
build_shape("dummy_0stems.onnx", out_shape=(1, 0, 2, N))
build_shape("dummy_monooutput.onnx", out_shape=(1, 4, 1, N))
build_shape("dummy_lenmismatch.onnx", out_shape=(1, 4, 2, N // 2))
