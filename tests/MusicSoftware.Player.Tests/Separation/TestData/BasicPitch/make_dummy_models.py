"""採譜モデル（Basic Pitch）の形の確認用の小さな ONNX モデルを作る（OnnxBasicPitchModel.Validate のテスト用）。

本物: 入力 "serving_default_input_2:0" [n, 43844, 1] float
     → 出力 note "StatefulPartitionedCall:1"・onset ":2" [n, 172, 88] float、contour ":0" [n, 172, 264] float
bp_double_input.onnx: 入力の型だけが double
bp_double_output.onnx: note の出力の型だけが double
bp_rank2_input.onnx / bp_channels_input.onnx: 入力の形が [n, 43844] / [n, 43844, 2]
bp_rank2_output.onnx / bp_frames_output.onnx: note の出力の形が [n, 88] / [n, 171, 88]
作り直すとき: pip install onnx を入れてから python make_dummy_models.py
"""
import onnx
from onnx import TensorProto, helper

F = TensorProto.FLOAT
D = TensorProto.DOUBLE
IN = "serving_default_input_2:0"


def build(path, in_type=F, note_type=F, in_shape=("n", 43844, 1), note_shape=(1, 172, 88)):
    nodes = []
    outputs = []
    for name, typ, shape in [("StatefulPartitionedCall:1", note_type, list(note_shape)), ("StatefulPartitionedCall:2", F, [1, 172, 88])]:
        value = helper.make_tensor("v_" + name, typ, [1], [0.0])
        nodes.append(helper.make_node("Constant", [], [name], value=value))
        outputs.append(helper.make_tensor_value_info(name, typ, shape))
    graph = helper.make_graph(nodes, "dummy_basic_pitch", [helper.make_tensor_value_info(IN, in_type, list(in_shape))], outputs)
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", 17)])
    model.ir_version = 8
    onnx.checker.check_model(model)
    onnx.save(model, path)


build("bp_double_input.onnx", in_type=D)
build("bp_double_output.onnx", note_type=D)
build("bp_rank2_input.onnx", in_shape=("n", 43844))
build("bp_channels_input.onnx", in_shape=("n", 43844, 2))
build("bp_rank2_output.onnx", note_shape=(1, 88))
build("bp_frames_output.onnx", note_shape=(1, 171, 88))
